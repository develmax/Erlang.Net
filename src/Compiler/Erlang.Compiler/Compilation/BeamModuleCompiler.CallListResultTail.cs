using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MapDecision(
            Atom Key,
            Atom? Excluded,
            Expr.Call Action,
            Term Reason
        );
        private sealed record ListRequirement(string Variable, Atom? Alternate, Expr.Call Failure);

        private bool TryEmitMapValidation(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Case { Value: Expr.Variable subject } choice,
                        Expr.Match { Pattern: MapPattern pattern, Value: Expr.Variable source } match,
                        Expr.Binary
                            {
                                Operator: ErlangOperators.OrElse, Left: Expr.Call
                                {
                                    Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Member,
                                    Arguments: [Expr.Variable tested, var members]
                                } predicate, Right: Expr.Call reject
                            }, _, .., Expr.Variable returned]
                        } body
                    }]
                || input.Name != subject.Name || input.Name != source.Name || input.Name != returned.Name
                || ReadAtomMapFields(pattern) is not { } fields || !DistinctBindings([input, .. fields.Select(f => f.Variable)])
                || fields.Length != body.Items.Count - 3 || fields.All(f => f.Variable.Name != tested.Name)
                || !AttributeLiteral.TryNormalizeConstant(members, out Term domain) || !IsFailure(reject, input.Name)
                || choice.Clauses.Count < 4 || choice.Clauses.Count % 2 != 0
                || !owner.HasMapEntryFact((function.Name, 1), 0))
            {
                return false;
            }

            // Read the discriminant once. Each group must use the same field in
            // both rows and must have disjoint success and failure paths.
            var groups = new SortedDictionary<Atom, MapDecision>(MapKeyOrder);
            Atom? selector = null;
            for (int i = 0; i < choice.Clauses.Count; i += 2)
            {
                var a = choice.Clauses[i];
                var b = choice.Clauses[i + 1];
                if (ReadKeyedPattern(a) is not { } first || ReadKeyedPattern(b) is not { } second
                    || first.Key.Name != second.Key.Name || first.Value.Name != second.Value.Name
                    || first.Payload.Name != second.Payload.Name || selector is not null && first.Key.Name != selector.Name
                    || a.Body is not Expr.Literal || b is not
                    {
                        Guard: null,
                        Body: Expr.Call { Arguments: [var reason, Expr.Variable state] } action
                    }
                    || state.Name != input.Name || !TryResolveOrdinaryCallTarget(action, out _)
                    || !AttributeLiteral.TryNormalizeConstant(reason, out Term detail))
                {
                    return false;
                }

                Atom? excluded = null;
                if (first.Target is Pattern.Variable value && DistinctBindings(input, value)
                    && a.Guard is Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Call guard,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                            Left: Expr.Variable variable, Right: Expr.Literal { Value: Atom sentinel }
                        }
                    }
                    && variable.Name == value.Name && IsTypeCheck(guard, AutoImportNames.IsAtom, value.Name)
                    && second.Target is Pattern.Literal { Value: Atom same } && same.Name == sentinel.Name)
                {
                    excluded = sentinel;
                }
                else if (a.Guard is not null || first.Target is not Pattern.List { Items: [var head], Tail: { } tail }
                    || !IsWildcard(head) || !IsWildcard(tail) || !IsEmptyListPattern(second.Target))
                {
                    return false;
                }

                selector = first.Key;
                if (!groups.TryAdd(first.Value, new(
                    first.Payload,
                    excluded,
                    action,
                    detail
                )))
                {
                    return false;
                }
            }

            var requirements = new List<ListRequirement>();
            foreach (Expr expression in body.Items.Skip(3).SkipLast(1))
            {
                if (expression is Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Call { Arguments: [Expr.Variable item] } check, Right: Expr.Call error
                    }
                    && IsTypeCheck(check, AutoImportNames.IsList, item.Name) && IsFailure(error, input.Name))
                {
                    requirements.Add(new(item.Name, null, error));
                }
                else if (expression is Expr.If
                {
                    Clauses: [
                    { Guard: Expr.Call { Arguments: [Expr.Variable name] } list, Body: Expr.Literal },
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable test,
                            Right: Expr.Literal { Value: Atom alternative }
                        }, Body: Expr.Literal
                    },
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable last,
                            Right: Expr.Literal { Value: Atom complement }
                        }, Body: Expr.Call fail
                    }]
                }
                    && IsTypeCheck(list, AutoImportNames.IsList, name.Name) && name.Name == test.Name && name.Name == last.Name
                    && alternative.Name == complement.Name && IsFailure(fail, input.Name))
                {
                    requirements.Add(new(name.Name, alternative, fail));
                }
                else
                {
                    return false;
                }
            }

            var slots = fields.Reverse().Where(f => f.Variable.Name != tested.Name)
                .Select((field, index) => (field.Variable.Name, index)).ToDictionary(entry => entry.Name, entry => entry.index);
            if (!slots.Keys.ToHashSet().SetEquals(requirements.Select(r => r.Variable)))
            {
                return false;
            }

            int saved = slots.Count;
            int frame = saved + 1;
            var targets = groups.Reverse().ToDictionary(pair => pair.Key,
                pair => (Arm: Label(), Next: Label(), Call: pair.Value.Excluded is null ? 0 : Label()));
            int join = Label();
            var alternatives = requirements.Select(r => r.Alternate is null ? (0, 0) : (Label(), Label())).ToArray();
            var failures = requirements.Select(r => r.Failure).Prepend(reject).ToArray();
            int[] errors = failures.Select(_ => Label()).Reverse().ToArray();
            int badmatch = Label();
            int mismatch = Label();

            EmitBranchFrame(1, saved);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                mismatch,
                (selector!, XRegisterTag, 0)
            );
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, mismatch);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, groups.Count * 2);
            foreach (var key in groups.Keys)
            {
                owner.LiteralOperand(key);
                owner.Operand(LabelTag, targets[key].Arm);
            }

            foreach (var (key, plan) in groups.Reverse())
            {
                var target = targets[key];
                Mark(target.Arm);
                EmitKnownMapFields(
                    YRegisterTag,
                    saved,
                    mismatch,
                    (plan.Key, XRegisterTag, 0)
                );
                if (plan.Excluded is { } atom)
                {
                    owner.Op(IsAtom, LabelTag, target.Next);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitAtomTest(
                        0,
                        atom.Name,
                        join,
                        AtomTypeBits
                    );
                    JumpTo(target.Call);
                    Mark(target.Next);
                    owner.EmitAtomTest(0, atom.Name, mismatch);
                    Mark(target.Call);
                }
                else
                {
                    owner.EmitNonemptyList(0, target.Next);
                    JumpTo(join);
                    Mark(target.Next);
                    owner.EmitNilTest(XRegisterTag, 0, mismatch);
                }

                ReloadOutgoingY(saved, 1);
                owner.EmitConstant(plan.Reason, 0);
                EmitBranchCall(plan.Action, location);
                if (key.Name != groups.Keys.First().Name)
                {
                    JumpTo(join);
                }
            }

            Mark(join);
            EmitKnownMapFields(
                YRegisterTag,
                saved,
                badmatch,
                fields.Select(f => f.Variable.Name == tested.Name
                ? (f.Key, (int)XRegisterTag, 0) : (f.Key, (int)YRegisterTag, slots[f.Variable.Name])).ToArray()
            );
            owner.EmitConstant(domain, 1);
            EmitBranchCall(predicate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, errors[0]);
            for (int i = 0; i < requirements.Count; i++)
            {
                int slot = slots[requirements[i].Variable];
                var (test, skip) = alternatives[i];
                owner.Op(IsList, LabelTag, test == 0 ? errors[i + 1] : test);
                owner.Operand(YRegisterTag, slot);
                if (requirements[i].Alternate is { } alternative)
                {
                    JumpTo(skip);
                    Mark(test);
                    owner.Op(ExactEqualTest, LabelTag, errors[i + 1]);
                    owner.Operand(YRegisterTag, slot);
                    owner.LiteralOperand(alternative);
                    Mark(skip);
                }
            }

            ReloadOutgoingY(saved, 0);
            owner.EmitFrameReturn(frame);
            for (int i = failures.Length - 1; i >= 0; i--)
            {
                Mark(errors[i]);
                var fail = failures[i];
                if (fail.Arguments.Count == 2)
                {
                    ReloadOutgoingY(saved, 1);
                }

                owner.EmitConstant(((Expr.Literal)fail.Arguments[0]).Value, 0);
                EmitBranchTail(fail, frame, location);
            }

            Mark(badmatch);
            owner.EmitLine(match.SourceLine > 0 ? new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine) : location);
            owner.Op(BadMatch, YRegisterTag, saved);
            Mark(mismatch);
            if (CaseSourceLocation(choice) is { } line)
            {
                owner.EmitLine(line);
            }

            owner.Op(CaseEnd, YRegisterTag, saved);

            return true;

            bool IsFailure(Expr.Call call, string map) =>
                call.Function == AutoImportNames.Error && TryResolveOrdinaryCallTarget(call, out var module, true)
                && module == ErlangModuleNames.Module
                && (call.Arguments is [Expr.Literal] || call.Arguments is [Expr.Literal, Expr.Variable arg] && arg.Name == map);
        }

        private bool TryEmitFiniteEffects(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable first, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Case { Value: Expr.Variable selector, Clauses: [var a, var b] }, .., Expr.Call last]
                    } sequence
                } row]
                || !HasUnconditionalParameters(row) || selector.Name != first.Name
                || ReadEffectArm(a) is not { } left || ReadEffectArm(b) is not { } right || left.Key == right.Key
                || last.Arguments is not [var final] || !AttributeLiteral.TryNormalizeConstant(final, out Term argument)
                || !TryResolveOrdinaryCallTarget(last, out var module, true) || module is null
                || ReadFiniteAtomArguments(function, 0, requireInferredAtomType: false) is not { } finite
                || !finite.SetEquals([left.Key, right.Key]))
            {
                return false;
            }

            var effects = new List<(Expr.Call Call, Term? Constant, Expr.Call? Nested)>();
            foreach (var expression in sequence.Items.Skip(1).SkipLast(1))
            {
                if (expression is not Expr.Call { Arguments: [var arg] } effect || !TryResolveOrdinaryCallTarget(effect, out _))
                {
                    return false;
                }

                if (arg is Expr.Call { Arguments: [] } nested && TryResolveOrdinaryCallTarget(nested, out _))
                {
                    effects.Add((effect, null, nested));
                }
                else if (AttributeLiteral.TryNormalizeConstant(arg, out var value))
                {
                    effects.Add((effect, value, null));
                }
                else
                {
                    return false;
                }
            }

            // The first call kills every parameter. Allocate only the continuation
            // and keep the selector alive until it has chosen an effect.
            if (TermOrder.Compare(left.Key, right.Key, exact: true) > 0)
            {
                (left, right) = (right, left);
            }

            int fallback = Label();
            int join = Label();
            EmitFrameAllocation(1, 0);
            owner.EmitAtomTest(0, right.Key.Name, fallback);
            owner.EmitConstant(right.Item, 0);
            EmitBranchCall(right.Call, location);
            JumpTo(join);
            Mark(fallback);
            owner.EmitConstant(left.Item, 0);
            EmitBranchCall(left.Call, location);
            Mark(join);
            var at = location;
            foreach (var (call, value, nested) in effects)
            {
                if (nested is not null)
                {
                    at = EmitBranchCall(nested, at);
                }
                else
                {
                    owner.EmitConstant(value!, 0);
                }

                at = EmitBranchCall(call, at);
            }

            owner.EmitConstant(argument, 0);
            EmitBranchTail(last, 0, at);

            return true;

            (Atom Key, Expr.Call Call, Term Item)? ReadEffectArm(Clause arm) =>
                arm is { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }], Body: Expr.Call { Arguments: [var arg] } call }
                    && TryResolveOrdinaryCallTarget(call, out _) && AttributeLiteral.TryNormalizeConstant(arg, out Term item)
                    ? (key, call, item) : null;
        }

        private bool IsBoundMapRead(Expr.Call call, string source) =>
            call is { DynamicRemote: false, Arguments: [Expr.Literal, Expr.Variable input] }
            && source == input.Name && (call is { Module: MapModuleNames.Module, Function: MapModuleNames.Get }
                || call.Function == ErlangModuleNames.MapGet && owner.ResolvesErlangBif(call));

        private BeamSourceLocation EmitBoundMapRead(
            Expr.Call call,
            int sourceTag,
            int source,
            int destination,
            BeamSourceLocation previous
        )
        {
            owner.EmitCallLine(call, previous);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
            owner.LiteralOperand(((Expr.Literal)call.Arguments[0]).Value);
            owner.EmitTypedRegister(source, MapTypeBits, registerTag: sourceTag);
            owner.Operand(XRegisterTag, destination);

            return CallLocation(call, previous);
        }

        private bool TryEmitConditionalAppend(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable map],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Pattern.Variable alternatives, Value: Expr.Case
                                {
                                    Value: Expr.Call selector, Clauses: [
                                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom a }], Body: var first },
                                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom b }], Body: var second }]
                                } choice
                            },
                        Expr.Match { Pattern: Pattern.Variable option, Value: Expr.Call get },
                        Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.List { Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Call read] }], Tail: Expr.Variable tail },
                                Right: Expr.ListComprehension
                                {
                                    Items: [Expr.Tuple { Items: [Expr.Literal key, Expr.Variable item] }],
                                    Qualifiers: [ComprehensionQualifier.Filter
                                    {
                                        Expression: Expr.Binary
                                        {
                                            Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                                            Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom excluded }
                                        }
                                    }]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(map, alternatives, option) || a.Name == b.Name || tail.Name != alternatives.Name
                || item.Name != option.Name || tested.Name != option.Name
                || !IsBoundMapRead(selector, map.Name) || !IsBoundMapRead(get, map.Name) || !IsBoundMapRead(read, map.Name)
                || !AttributeLiteral.TryNormalizeConstant(first, out var left) || !AttributeLiteral.TryNormalizeConstant(second, out var right)
                || !Proper(left) || !Proper(right) || !owner.HasMapEntryFact((function.Name, 1), 0))
            {
                return false;
            }

            // Pushing a leading cons through ++ is valid after evaluating the
            // head first. Keep its value across the call, then build the pair.
            if (TermOrder.Compare(a, b, exact: true) > 0)
            {
                (a, b) = (b, a);
                (left, right) = (right, left);
            }

            int high = Label();
            int low = Label();
            int join = Label();
            int include = Label();
            int append = Label();
            int mismatch = Label();
            var at = EmitBoundMapRead(
                selector,
                XRegisterTag,
                0,
                1,
                location
            );
            owner.EmitAtomSelection(
                1,
                mismatch,
                a.Name,
                low,
                b.Name,
                high
            );
            Mark(high);
            owner.EmitConstant(right, 1);
            JumpTo(join);
            Mark(low);
            owner.EmitConstant(left, 1);
            Mark(join);
            at = EmitBoundMapRead(
                get,
                XRegisterTag,
                0,
                2,
                at
            );
            EmitBoundMapRead(
                read,
                XRegisterTag,
                0,
                0,
                at
            );
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(2, excluded.Name, include);
            owner.EmitConstant(Nil.Value, 0);
            JumpTo(append);
            Mark(include);
            EmitOwnedRecordHeap(5, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key.Value);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            Mark(append);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(mismatch);
            if (CaseSourceLocation(choice) is { } source)
            {
                owner.EmitLine(source);
            }

            owner.Op(CaseEnd, XRegisterTag, 1);

            return true;

            static bool Proper(Term value)
            {
                while (value is Cons cell)
                {
                    value = cell.Tail;
                }

                return value is Nil;
            }
        }

        private void EmitKnownMapFields(
            int tag,
            int source,
            int failure,
            params (Atom Key, int Tag, int Register)[] fields
        )
        {
            owner.Op(GetMapElements, LabelTag, failure);
            owner.EmitTypedRegister(source, MapTypeBits, registerTag: tag);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Length * 2);
            foreach (var field in fields.OrderByDescending(field => field.Key, MapKeyOrder))
            {
                owner.LiteralOperand(field.Key);
                owner.Operand(field.Tag, field.Register);
            }
        }

        private static (Atom Key, Atom Value, Atom Payload, Pattern Target)? ReadKeyedPattern(Clause row)
        {
            if (row.Patterns is not [MapPattern { Fields: [var first, var second] }])
            {
                return null;
            }

            return first.Key is Expr.Literal { Value: Atom key } && first.Value is Pattern.Literal { Value: Atom tag }
                && second.Key is Expr.Literal { Value: Atom payload } && key.Name != payload.Name
                    ? (key, tag, payload, second.Value) : null;
        }

        private bool TryEmitKeyedProjection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty], Body: Expr.Call
                    { Module: null, DynamicRemote: false, Arguments: [Expr.Call { Arguments: [] } seed] } initial
                },
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable map, Value: Expr.Call
                            {
                                Module: null,
                                DynamicRemote: false, Arguments: [Expr.Variable arg]
                            } producer
                        },
                        var action,
                        Expr.Match
                        {
                            Pattern: Pattern.Literal { Value: Atom expected },
                            Value: Expr.Call { Arguments: [Expr.Call read] } verify
                        } check,
                        Expr.Case { Value: Expr.Variable subject, Clauses.Count: >= 2 } choice]
                    }
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(input, map) || input.Name != arg.Name || subject.Name != map.Name
                || !entries.TryGetValue((initial.Function, 1), out int entry) || !TryResolveOrdinaryCallTarget(seed, out _)
                || !TryResolveOrdinaryCallTarget(verify, out _) || !IsBoundMapRead(read, map.Name)
                || ReadConsArgument(action, map.Name) is not { } effect
                || !entries.ContainsKey((producer.Function, 1)) || owner.IsDeclaredNative((producer.Function, 1))
                || (owner.layoutProbeSource ?? owner).ReadPrivateEntryFacts()?.ProvesMapResult((producer.Function, 1)) != true)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, (Atom Field, Expr.Call Convert, Expr.Call Call)>(MapKeyOrder);
            Atom? selector = null;
            foreach (var row in choice.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Body: Expr.Call
                        {
                            Module: not null, Arguments:
                    [Expr.Variable item, Expr.Call { Arguments: [Expr.Variable state] } convert]
                        } call
                    }
                    || ReadKeyedPattern(row) is not { Target: Pattern.Variable field } pattern
                    || !DistinctBindings(input, map, field) || field.Name != item.Name || map.Name != state.Name
                    || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(call, out _)
                    || selector is not null && pattern.Key.Name != selector.Name
                    || !arms.TryAdd(pattern.Value, (pattern.Payload, convert, call)))
                {
                    return false;
                }

                selector = pattern.Key;
            }

            int other = Label();
            var labels = arms.Keys.Reverse().ToDictionary(key => key, _ => Label());
            int mismatch = Label();
            int badmatch = Label();
            owner.EmitNilTest(XRegisterTag, 0, other);
            EmitFrameAllocation(0, 0);
            EmitBranchCall(seed, location);
            EmitTailLocal(owner.LocalCallTarget(initial.Function, 1, entry), 1, 0);
            Mark(other);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(producer, location);
            EmitOwnedRecordHeap(2, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(effect.Suffix);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(effect.Prefix, 0);
            at = EmitBranchCall(effect.Call, at);
            at = EmitBoundMapRead(
                read,
                YRegisterTag,
                1,
                0,
                at
            );
            at = EmitBranchCall(verify, at);
            owner.EmitAtomTest(0, expected.Name, badmatch);
            EmitKnownMapFields(
                YRegisterTag,
                1,
                mismatch,
                (selector!, XRegisterTag, 0)
            );
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, mismatch);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, arms.Count * 2);
            foreach (var key in arms.Keys)
            {
                owner.LiteralOperand(key);
                owner.Operand(LabelTag, labels[key]);
            }

            foreach (var (key, arm) in arms.Reverse())
            {
                Mark(labels[key]);
                EmitKnownMapFields(
                    YRegisterTag,
                    1,
                    mismatch,
                    (arm.Field, YRegisterTag, 0)
                );
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                var previous = EmitBranchCall(arm.Convert, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitBranchTail(arm.Call, 1, previous);
            }

            Mark(mismatch);
            if (CaseSourceLocation(choice) is { } line)
            {
                owner.EmitLine(line);
            }

            owner.Op(CaseEnd, YRegisterTag, 1);
            Mark(badmatch);
            EmitAccumulatorMatchFailure(
                check,
                verify,
                XRegisterTag,
                0
            );

            return true;
        }

        private sealed record ConsArgument(Expr.Call Call, Term Prefix, Term Suffix);

        private ConsArgument? ReadConsArgument(Expr expression, string name)
        {
            if (expression is not Expr.Call { Arguments: [var prefix, Expr.List { Items: [Expr.Variable head, ..] } list] } action
                || head.Name != name || !TryResolveOrdinaryCallTarget(action, out _)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term first)
                || !AttributeLiteral.TryNormalizeConstant(new Expr.List(list.Items.Skip(1).ToArray(), list.Tail), out Term rest))
            {
                return null;
            }

            return new(action, first, rest);
        }

        private BeamSourceLocation EmitConsArgument(
            ConsArgument action,
            int sourceTag,
            int? field,
            int expired,
            int kept,
            BeamSourceLocation previous
        )
        {
            EmitOwnedRecordHeap(2, sourceTag == XRegisterTag ? 1 : 0);
            if (field is int index)
            {
                owner.EmitTuplePart(0, index, 0);
            }

            owner.Op(PutList, sourceTag, 0);
            owner.LiteralOperand(action.Suffix);
            owner.Operand(XRegisterTag, 1);
            if (expired > 0)
            {
                EmitRangeTrim(expired, kept);
            }

            owner.EmitConstant(action.Prefix, 0);

            return EmitBranchCall(action.Call, previous);
        }

        private static bool IsNullaryClosureArgument(FunctionDefinition caller, Expr.Call site)
        {
            if (site.Arguments[0] is Expr.Fun { Clauses: [{ Patterns: [] }, ..] } or Expr.FunctionReference { Arity: 0 })
            {
                return true;
            }

            return site.Arguments[0] is Expr.Variable target && caller.Clauses.Any(clause =>
                clause.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable binding,
                        Value: Expr.Fun { Clauses: [{ Patterns: [] }, ..] }
                    },
                        Expr.Call last]
                } && binding.Name == target.Name && ReferenceEquals(last, site));
        }

        private bool TryEmitCaughtCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Arity != 1 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 1))
                || function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: var body }]
                || !DistinctBindings(input))
            {
                return false;
            }

            return body switch
            {
                Expr.Sequence { Items: [Expr.Call { Arguments: [] } before, Expr.Case dispatch] } =>
                    TryEmitCaughtCallback(
                        function,
                        input.Name,
                        before,
                        dispatch
                    ),
                Expr.Case choice => TryEmitNestedCatchDispatch(input.Name, choice),
                _ => false
            };
        }

        private bool TryEmitCaughtCallback(
            FunctionDefinition function,
            string binding,
            Expr.Call before,
            Expr.Case dispatch
        )
        {
            if (dispatch is not
                {
                    Value: Expr.Catch
                    {
                        Operand: Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag },
                        Expr.Apply { Function: Expr.Variable target, Arguments: [] } apply]
                        }
                    },
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom success }, var ignored] }],
                        Body: Expr.Call finish
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom fail }, Pattern.Variable reason] }],
                        Body: Expr.Sequence { Items: [var reportReason, Expr.Call terminate] }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Variable any],
                        Body: Expr.Sequence { Items: [var reportOther, Expr.Call other] }
                    }]
                }
                || target.Name != binding || !TryResolveOrdinaryCallTarget(before, out _)
                || success.Name != tag.Name || fail.Name == success.Name || !IsWildcard(ignored)
                || !DistinctBindings(reason) || !DistinctBindings(any) || reason.Name == binding || any.Name == binding
                || ReadConsArgument(reportReason, reason.Name) is not { } first
                || ReadConsArgument(reportOther, any.Name) is not { } second
                || new[] { finish, terminate, other }.Any(call => call is not
                { Arguments: [], Module: null, DynamicRemote: false } || !entries.ContainsKey((call.Function, 0))))
            {
                return false;
            }

            int landing = Label();
            int accepted = Label();
            int rejected = Label();
            int fallback = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(before, location);
            EnterCatch(1, landing);
            ReloadOutgoingY(0, 0);
            EmitFrameInitialization(0, 1);
            // Keep the arity check unless all incoming edges supply a fun/0.
            bool added = HasOnlyLocalCalls(function, 1, IsNullaryClosureArgument) && owner.provenCallbackSites.Add(apply);

            EmitFunctionValueCallOpcode(apply);
            if (added)
            {
                owner.provenCallbackSites.Remove(apply);
            }

            EmitTaggedRegisterResult(tag);
            EndCatch(1, landing);
            EmitTupleArityGuard(0, 2, fallback);
            owner.EmitTuplePart(0, 0, 1);
            if (TermOrder.Compare(fail, success, exact: true) < 0)
            {
                owner.EmitAtomSelection(
                    1,
                    fallback,
                    fail.Name,
                    rejected,
                    success.Name,
                    accepted
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    1,
                    fallback,
                    success.Name,
                    accepted,
                    fail.Name,
                    rejected
                );
            }

            Mark(accepted);
            Tail(finish);
            Mark(rejected);
            EmitConsArgument(
                first,
                XRegisterTag,
                1,
                0,
                2,
                at
            );
            Tail(terminate);
            Mark(fallback);
            EmitConsArgument(
                second,
                XRegisterTag,
                null,
                0,
                2,
                at
            );
            Tail(other);

            return true;

            void Tail(Expr.Call call) =>
                EmitTailLocal(owner.LocalCallTarget(call.Function, 0, entries[(call.Function, 0)]), 0, 2);
        }

        private bool TryEmitNestedCatchDispatch(string binding, Expr.Case choice)
        {
            if (choice is not
                {
                    Value: Expr.Catch
                    {
                        Operand: Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag },
                        Expr.Call { Arguments: [Expr.Variable argument, var extra] } producer]
                        }
                    },
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom accepted }, Pattern.Variable value] }],
                        Body: Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable use] } transform },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom rejected }, var ignored] }],
                                Body: Expr.Sequence { Items: [var report, Expr.Call exit] }
                            },
                            { Guard: null, Patterns: [Pattern.Variable result], Body: Expr.Variable identity }]
                        }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom other }, var skipped, Pattern.Variable detail] }],
                        Body: Expr.Sequence { Items: [var log, Expr.Call { Arguments: [Expr.Variable payload] } forward, Expr.Call abort] }
                    }]
                }
                || !DistinctBindings(value, result) || !DistinctBindings(detail)
                || argument.Name != binding || value.Name == binding || result.Name == binding || detail.Name == binding
                || !IsWildcard(ignored) || !IsWildcard(skipped) || tag.Name != accepted.Name
                || payload.Name != detail.Name || identity.Name != result.Name || use.Name != value.Name
                || !AttributeLiteral.TryNormalizeConstant(extra, out Term suffix)
                || !TryResolveOrdinaryCallTarget(producer, out _) || !TryResolveOrdinaryCallTarget(transform, out _)
                || !TryResolveOrdinaryCallTarget(forward, out _)
                || ReadConsArgument(log, binding) is not { } first || ReadConsArgument(report, binding) is not { } second
                || !KnownFailure(exit, out Term failureReason) || !KnownFailure(abort, out Term abortReason))
            {
                return false;
            }

            // The handlers have disjoint extents. Allocate tokens from the upper
            // end and reuse the expired outer token for the long tuple's payload.
            int outer = Label();
            int longArm = Label();
            int shortArm = Label();
            int inner = Label();
            int done = Label();
            int mismatch = Label();
            EmitFrameAllocation(1, 3);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(0, 0);
            EnterCatch(2, outer);
            owner.EmitConstant(suffix, 1);
            var at = EmitBranchCall(producer, location);
            EmitTaggedRegisterResult(tag);
            EndCatch(2, outer);
            owner.Op(IsTuple, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                shortArm,
                3,
                longArm,
                mismatch
            );

            Mark(longArm);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 2, 2);
            owner.EmitAtomTest(1, other.Name, mismatch);
            var previous = EmitConsArgument(
                first,
                YRegisterTag,
                null,
                2,
                1,
                at
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            previous = EmitBranchCall(forward, previous);
            owner.EmitConstant(abortReason, 0);
            EmitBranchTail(abort, 0, previous);

            Mark(shortArm);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, accepted.Name, mismatch);
            owner.EmitTuplePart(0, 1, 0);
            EnterCatch(1, inner);
            at = EmitBranchCall(transform, at);
            EndCatch(1, inner);
            owner.EmitCatchTagTest(0, rejected.Name, done);
            at = EmitConsArgument(
                second,
                YRegisterTag,
                null,
                3,
                0,
                at
            );
            owner.EmitConstant(failureReason, 0);
            EmitBranchTail(exit, 0, at);
            Mark(done);
            owner.EmitFrameReturn(3);
            Mark(mismatch);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            bool KnownFailure(Expr.Call call, out Term reason)
            {
                reason = Nil.Value;

                return call.Arguments is [var item] && IsControlTransfer(call.Function, 1)
                    && TryResolveOrdinaryCallTarget(call, out var module, true) && module == ErlangModuleNames.Module
                    && AttributeLiteral.TryNormalizeConstant(item, out reason);
            }
        }

        private bool TryEmitClosedListCalls(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitListResultDispatch(function) || recursiveClosure is null &&
                    (TryEmitConsCallArms(function, failure) || TryEmitConstantCallChain(function)),
                2 when recursiveClosure is null => TryEmitRecordUnpackDispatch(function, failure),
                _ => false
            };
        }

        private bool TryEmitListResultDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable argument] } producer,
                        Clauses: [_, ..,
                        {
                            Guard: null, Patterns: [var ignored],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [var reason, Expr.Variable original]
                            } reject
                        }]
                    } choice
                }]
                || !DistinctBindings(input) || argument.Name != input.Name || original.Name != input.Name
                || !IsWildcard(ignored) || !entries.TryGetValue((reject.Function, 2), out int local)
                || !AttributeLiteral.TryNormalizeConstant(reason, out var constant)
                || !ReturnsClosedList(producer, []))
            {
                return false;
            }

            var arms = new SortedDictionary<int, (Expr.Call Call, List<(int, Term)> Defaults)>();
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Pattern.List { Items.Count: > 0, Tail: null } list],
                        Body: Expr.Call { Module: not null } call
                    }
                    || list.Items.Count >= FirstReservedXRegister - 1 || call.Arguments.Count >= FirstReservedXRegister
                    || call.Arguments.Count < list.Items.Count || !TryResolveOrdinaryCallTarget(call, out _)
                    || list.Items.Any(item => item is not Erlang.Pattern.Variable)
                    || !DistinctBindings([input, .. list.Items.Cast<Pattern.Variable>()]))
                {
                    return false;
                }

                var defaults = new List<(int, Term)>();
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    if (i < list.Items.Count)
                    {
                        if (call.Arguments[i] is not Expr.Variable use || use.Name != ((Pattern.Variable)list.Items[i]).Name)
                        {
                            return false;
                        }
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(call.Arguments[i], out var value))
                    {
                        defaults.Add((i, value));
                    }
                    else
                    {
                        return false;
                    }
                }

                if (!arms.TryAdd(list.Items.Count, (call, defaults)))
                {
                    return false;
                }
            }

            // Each remaining tail is proper by the producer's return proof. Failure
            // of is_nonempty_list can therefore select the shorter row directly.
            int longest = arms.Keys.Last();
            var shorter = arms.Keys.Reverse().Skip(1).ToDictionary(length => length, _ => Label());
            int invalid = Label();
            EmitBranchFrame(1, 0);
            var at = EmitBranchCall(producer, location);
            for (int depth = 0; depth < longest; depth++)
            {
                owner.EmitNonemptyList(0, shorter.GetValueOrDefault(depth, invalid));
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    depth + 1,
                    XRegisterTag,
                    0
                );
            }

            owner.Op(IsNil, LabelTag, invalid);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            foreach (var (length, plan) in arms.Reverse())
            {
                if (length != longest)
                {
                    Mark(shorter[length]);
                }

                for (int i = 0; i < length; i++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 1,
                        XRegisterTag,
                        i
                    );
                }

                foreach (var (index, value) in plan.Defaults)
                {
                    owner.EmitConstant(value, index);
                }

                EmitBranchTail(plan.Call, 1, at);
            }

            Mark(invalid);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(constant, 0);
            EmitTailLocal(owner.LocalCallTarget(reject.Function, 2, local), 2, 1);

            return true;
        }

        private bool TryEmitConsCallArms(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: Expr.Call { Function: AutoImportNames.IsAtom, Arguments: [Expr.Variable tested] } guard },
                { Guard: null },
                { Patterns: [var empty], Guard: null, Body: Expr.List { Items: [], Tail: null } or Expr.Literal { Value: Nil } }]
                || !owner.ResolvesErlangBif(guard) || !IsEmptyListPattern(empty))
            {
                return false;
            }

            var arms = new List<(Expr.Call? Prepare, Expr.Call Map, Expr.Call Recur)>();
            foreach (var row in function.Clauses.Take(2))
            {
                if (row is not
                    {
                        Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }],
                        Body: Expr.List
                        {
                            Items: [Expr.Call { Arguments: [var argument] } map],
                            Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable more] } recur
                        }
                    }
                    || !DistinctBindings(head, rest) || more.Name != rest.Name || recur.Function != function.Name
                    || !TryResolveOrdinaryCallTarget(map, out _)
                    || (row.Guard is not null && tested.Name != head.Name))
                {
                    return false;
                }

                var prepare = argument as Expr.Call;
                if (prepare is not null)
                {
                    if (prepare.Arguments is not [Expr.Variable item] || item.Name != head.Name
                        || !TryResolveOrdinaryCallTarget(prepare, out _))
                    {
                        return false;
                    }
                }
                else if (argument is not Expr.Variable field || field.Name != head.Name)
                {
                    return false;
                }

                arms.Add((prepare, map, recur));
            }

            int plain = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(IsAtom, LabelTag, plain);
            owner.Operand(XRegisterTag, 1);
            for (int i = 0; i < arms.Count; i++)
            {
                if (i != 0)
                {
                    Mark(plain);
                }

                var (prepare, map, recur) = arms[i];
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                var at = prepare is null ? location : EmitBranchCall(prepare, location);
                at = EmitBranchCall(map, at);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCall(recur, at);
                EmitOwnedRecordHeap(2, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitConstantCallChain(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable initial, Value: var seed },
                    Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.Call
                            {
                                Arguments: [var prefix,
                            Expr.Call { Arguments: [Expr.Variable subject, Expr.Variable state] } start]
                            } middle]
                        } last]
                    }
                }]
                || !DistinctBindings(input, initial) || input.Name != subject.Name || initial.Name != state.Name
                || !entries.TryGetValue((last.Function, 1), out int local)
                || !TryResolveOrdinaryCallTarget(start, out _) || !TryResolveOrdinaryCallTarget(middle, out _)
                || !AttributeLiteral.TryNormalizeConstant(seed, out var first)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var second))
            {
                return false;
            }

            // The seed is used exactly once and can occupy its outgoing register.
            // The constant prefix can be materialized after the nested call.
            EmitFrameAllocation(1, 0);
            owner.EmitConstant(first, 1);
            var at = EmitBranchCall(start, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(second, 0);
            EmitBranchCall(middle, at);
            EmitTailLocal(owner.LocalCallTarget(last.Function, 1, local), 1, 0);

            return true;
        }

        private bool TryEmitRecordUnpackDispatch(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var first, Pattern.Variable context],
                    Body: Expr.Call { Arguments: [.., Expr.Variable forwarded] } call
                },
                {
                    Guard: null, Patterns: [var second, Pattern.Variable unused],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Literal reason]
                    } error
                }]
                || ReadStateHead(first) is not { } record || ReadStateHead(second) is not { } other
                || !ContainsOnlyFields(record) || !ContainsOnlyFields(other)
                || !DistinctBindings(record.Alias, context) || other.Alias.Name == unused.Name
                || record.Width <= other.Width || record.Width < 3 || record.Width >= FirstReservedXRegister
                || call.Arguments.Count != record.Width || context.Name != forwarded.Name
                || !TryResolveOrdinaryCallTarget(call, out _) || !owner.ResolvesErlangBif(error))
            {
                return false;
            }

            // A successful tag and arity test dominates every projection.
            int width = record.Width;
            for (int i = 0; i < width - 1; i++)
            {
                if (call.Arguments[i] is not Expr.RecordAccess { Value: Expr.Variable source } access
                    || source.Name != record.Alias.Name || record.Tag.Name != access.Name
                    || access.Arity != width || access.Index != i + 1)
                {
                    return false;
                }
            }

            int unpack = Label();
            int reject = Label();
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                other.Width,
                reject,
                width,
                unpack,
                failure
            );
            Mark(unpack);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, record.Tag.Name, failure);
            var moves = new List<(int, int)>();
            for (int i = 1; i < width; i++)
            {
                int slot = i == width - 1 ? 0 : i + 1;
                owner.EmitTuplePart(0, i, slot);
                moves.Add((i - 1, slot));
            }

            moves.Add((width - 1, 1));
            owner.EmitOrderedTailMoves(moves, []);
            EmitPreparedTail(call, location);
            Mark(reject);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, other.Tag.Name, failure);
            owner.EmitConstant(reason.Value, 0);
            EmitPreparedTail(error, location);

            return true;
        }

        private bool TryEmitCallListResultTail(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable tags],
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable result,
                                Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Variable left, Expr.Variable right]
                                } call
                            },
                                Expr.Case
                            {
                                Value: Expr.Variable tested,
                                Clauses:
                                    [
                                    {
                                        Guard: null, Patterns: [AliasPattern alias],
                                        Body: Expr.Call
                                        {
                                            Module: null, DynamicRemote: false,
                                            Arguments: [Expr.Variable forwarded]
                                        } consumer
                                    },
                                    {
                                        Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable unchanged
                                    }
                                    ]
                            }
                            ]
                    }
                }
                ]
                || !TryReadPatternAlias(alias, out var binding, out var shape)
                || shape is not Pattern.List
                {
                    Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                    Tail: Pattern.Variable { Name: VariableScopeNames.Wildcard }
                }
                || !DistinctBindings(
                    input,
                    tags,
                    result,
                    binding,
                    fallback
                )
                || left.Name != input.Name || right.Name != tags.Name || tested.Name != result.Name
                || forwarded.Name != binding.Name || unchanged.Name != fallback.Name
                || !entries.TryGetValue((call.Function, 2), out int entry)
                || !entries.TryGetValue((consumer.Function, 1), out int tail))
            {
                return false;
            }

            int direct = Label();
            EmitFrameAllocation(2, 0);
            owner.EmitCallLine(call, location);
            owner.EmitFieldCall(2, entry);
            owner.EmitNonemptyList(0, direct);
            owner.EmitCallLine(consumer, CallLocation(call, location));
            EmitTailLocal(tail, 1, 0);
            Mark(direct);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
