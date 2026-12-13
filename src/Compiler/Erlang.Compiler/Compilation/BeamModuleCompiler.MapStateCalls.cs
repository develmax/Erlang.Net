using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private const int MapTypeBits = 1 << 6;

    private sealed partial class GeneralEmitter
    {
        private sealed record PrefixMapStep(
            Expr.Map Update,
            SortedDictionary<Atom, Term?> Replacements,
            Expr.Call? Convert,
            Expr.Match? Match,
            Atom? Read,
            Expr.Binary? Append
        );

        private PrefixMapStep? ReadPrefixMapStep(
            Expr body,
            string function,
            Pattern.Variable state,
            Pattern.Variable rest,
            Pattern.Variable? item
        )
        {
            Expr.Match? match = null;
            Atom? read = null;
            Pattern.Variable? prior = null;
            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom k }, Value: Pattern.Variable p }] },
                        Value: Expr.Variable map
                    } check, var tail]
                })
            {
                if (map.Name != state.Name || item is null || !DistinctBindings(
                    state,
                    rest,
                    item,
                    p
                ) || check.SourceLine <= 0)
                {
                    return null;
                }

                match = check;
                read = k;
                prior = p;
                body = tail;
            }

            if (body is not Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable next, Expr.Map
                    {
                        FailureSourceLine: > 0, Fields.Count: > 0,
                        Base: Expr.Variable source
                    } update]
                } recur
                || recur.Function != function || next.Name != rest.Name || source.Name != state.Name
                || !DistinctBindings(state, rest) || item is not null && !DistinctBindings(state, rest, item))
            {
                return null;
            }

            var replacements = new SortedDictionary<Atom, Term?>(MapKeyOrder);
            Expr.Call? convert = null;
            Expr.Binary? append = null;
            bool used = false;
            foreach (var field in update.Fields)
            {
                if (field is not { Exact: true, Key: Expr.Literal { Value: Atom key } } || replacements.ContainsKey(key))
                {
                    return null;
                }

                if (AttributeLiteral.TryNormalizeConstant(field.Value, out Term value))
                {
                    replacements.Add(key, value);
                    continue;
                }

                if (used || item is null)
                {
                    return null;
                }

                if (field.Value is Expr.Call { Arguments: [Expr.Variable arg] } call && arg.Name == item.Name
                    && TryResolveOrdinaryCallTarget(call, out _))
                {
                    convert = call;
                }
                else if (field.Value is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable old,
                    Right: Expr.List { Items: [Expr.Variable element], Tail: null }
                } operation
                    && old.Name == prior?.Name && element.Name == item.Name)
                {
                    append = operation;
                }
                else if (field.Value is not Expr.Variable variable || variable.Name != item.Name)
                {
                    return null;
                }

                used = true;
                replacements.Add(key, null);
            }

            return used == (item is not null) && (match is null) == (append is null)
                ? new(
                    update,
                    replacements,
                    convert,
                    match,
                    read,
                    append
                ) : null;
        }

        private bool TryEmitPrefixMapLoop(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, 2)) || function.IsInlineFailure || function.Arity != 2
                || !entries.TryGetValue((function.Name, 2), out int local)
                || function.Clauses is not [
                { Guard: null, Patterns: [var empty, Pattern.Variable initial], Body: Expr.Variable identity },
                {
                    Patterns: [Pattern.List { Items: [AliasPattern alias], Tail: Pattern.Variable rest }, AliasPattern container],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom skipped }
                    },
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                            Expr.List { Items: [Expr.Variable original], Tail: Expr.Variable again },
                            Expr.Map
                        {
                            Base: Expr.Variable map, FailureSourceLine: > 0, Fields: [
                            {
                                Exact: true,
                                Key: Expr.Literal key, Value: Expr.Literal replacement
                            }]
                        } reset]
                    } retry
                },
                    _, _, ..,
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable current], Tail: Pattern.Variable more },
                        AliasPattern mode], Body: var consume
                },
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable unknown], Tail: Pattern.Variable remaining },
                        Pattern.Variable kept], Body: Expr.Sequence
                        {
                            Items: [var action,
                            Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable next, Expr.Variable unchanged]
                            } fallback]
                        }
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(initial) || initial.Name != identity.Name
                || !TryReadPatternAlias(alias, out var head, out var prefix)
                || prefix is not Pattern.List { Items: [Pattern.Literal { Value: Integer lead }], Tail: { } any } || !IsWildcard(any)
                || !TryReadPatternAlias(container, out var state, out var shape)
                || shape is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom probe }, Value: Pattern.Variable field }] }
                || !DistinctBindings(
                    head,
                    rest,
                    state,
                    field
                ) || tested.Name != field.Name || map.Name != state.Name
                || original.Name != head.Name || again.Name != rest.Name || retry.Function != function.Name
                || !TryReadPatternAlias(mode, out var held, out var shape2)
                || shape2 is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom marker }, Value: Pattern.Literal { Value: Atom active } }] }
                || ReadPrefixMapStep(
                    consume,
                    function.Name,
                    held,
                    more,
                    current
                ) is not { Append: not null } ordinary
                || !DistinctBindings(unknown, remaining, kept) || next.Name != remaining.Name || kept.Name != unchanged.Name
                || fallback.Function != function.Name || ReadConsArgument(action, unknown.Name) is not { } report
                || !owner.HasMapEntryFact((function.Name, 2), 1))
            {
                return false;
            }

            // Only merge literal strings after proving that each second element
            // selects a unique row. A failed suffix test must retry with the full
            // original head, including when the next item is missing.
            var rows = new SortedDictionary<int, (Term Suffix, PrefixMapStep Step)>();
            foreach (var row in function.Clauses.Skip(2).SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List { Items: [var token, ..], Tail: Pattern.Variable cursor } list, Pattern.Variable options]
                    }
                    || list.Items.Count > 2 || list.Items.Count == 2 && list.Items[1] is not Erlang.Pattern.Variable
                    || ReadGroundIntegerList(token) is not { Length: >= 2 } text || text[0] != lead.Value
                    || ReadPrefixMapStep(
                        row.Body,
                        function.Name,
                        options,
                        cursor,
                        list.Items.Count == 2 ? (Pattern.Variable)list.Items[1] : null
                    ) is not { } step
                    || !rows.TryAdd(text[1], (Cons.From(text.Skip(2).Select(i => Term.I(i))), step)))
                {
                    return false;
                }
            }

            int resume = Label();
            var labels = rows.Keys.Reverse().ToDictionary(k => k, _ => Label());
            int defaultArm = Label();
            int reportArm = Label();
            int done = Label();
            var failures = rows.Values.Reverse().Select(row => row.Step).Append(ordinary)
                .Where(row => row.Match is not null).Select(row => (Match: row.Match!, Label: Label())).ToArray();
            int target = owner.LocalCallTarget(function.Name, 2, local);
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitNonemptyList(2, defaultArm);
            owner.EmitListParts(
                2,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.Op(ExactEqualTest, LabelTag, defaultArm);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(lead);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                resume,
                (probe, XRegisterTag, 4)
            );
            owner.Op(ExactNotEqualTest, LabelTag, resume);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(skipped);
            owner.EmitLine(new(reset.FailureSourceFile ?? location.File, reset.FailureSourceLine));
            EmitMapInstruction(
                true,
                0,
                1,
                2,
                1,
                1
            );
            owner.LiteralOperand(key.Value);
            owner.LiteralOperand(replacement.Value);
            EmitTailLocal(target, 2, null);

            Mark(resume);
            owner.EmitNonemptyList(5, defaultArm);
            owner.EmitListParts(
                5,
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, defaultArm);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, rows.Count * 2);
            foreach (int code in rows.Keys)
            {
                owner.LiteralOperand(Term.I(code));
                owner.Operand(LabelTag, labels[code]);
            }

            foreach (var (code, row) in rows.Reverse())
            {
                Mark(labels[code]);
                if (row.Suffix is Nil)
                {
                    owner.EmitNilTest(XRegisterTag, 4, defaultArm);
                }
                else
                {
                    owner.Op(ExactEqualTest, LabelTag, defaultArm);
                    owner.Operand(XRegisterTag, 4);
                    owner.LiteralOperand(row.Suffix);
                }

                EmitStep(row.Step, true);
            }

            Mark(defaultArm);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                reportArm,
                (marker, XRegisterTag, 0)
            );
            owner.EmitAtomTest(0, active.Name, reportArm);
            EmitStep(ordinary, false);

            Mark(reportArm);
            EmitFrameAllocation(4, 2, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.Op(PutList, XRegisterTag, 2);
            owner.LiteralOperand(report.Suffix);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(report.Prefix, 0);
            EmitBranchCall(report.Call, location);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(target, 2, 2);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            foreach (var mismatch in failures)
            {
                Mark(mismatch.Label);
                owner.EmitLine(new(mismatch.Match.PreprocessorFile ?? location.File, mismatch.Match.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 1);
            }

            return true;

            void EmitStep(PrefixMapStep plan, bool literal)
            {
                bool consumeNext = literal && plan.Replacements.ContainsValue(null);
                bool frame = plan.Append is not null || plan.Convert is not null;
                if (consumeNext)
                {
                    owner.EmitNonemptyList(3, defaultArm);
                    if (plan.Convert is { } convert)
                    {
                        EmitFrameAllocation(4, 2);
                        SaveOutgoingX(1, 1);
                        owner.EmitListParts(
                            3,
                            XRegisterTag,
                            0,
                            YRegisterTag,
                            0
                        );
                        EmitBranchCall(convert, location);
                    }
                    else
                    {
                        owner.EmitListParts(
                            3,
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            2
                        );
                    }
                }

                if (plan.Append is { } append)
                {
                    int bad = failures.Single(item => ReferenceEquals(item.Match, plan.Match)).Label;
                    EmitKnownMapFields(
                        XRegisterTag,
                        1,
                        bad,
                        (plan.Read!, XRegisterTag, consumeNext ? 3 : 0)
                    );
                    EmitFrameAllocation(4, 2, 2);
                    SaveOutgoingX(consumeNext ? 2 : 3, 0);
                    SaveOutgoingX(1, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, consumeNext ? 0 : 2), null, 1);
                    if (consumeNext)
                    {
                        owner.MoveToX0(XRegisterTag, 3);
                    }

                    owner.EmitLine(new(plan.Update.FailureSourceFile ?? location.File,
                        append.SourceLine > 0 ? append.SourceLine : plan.Update.FailureSourceLine));
                    Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                }

                if (!frame)
                {
                    owner.EmitLine(new(plan.Update.FailureSourceFile ?? location.File, plan.Update.FailureSourceLine));
                }

                int live = frame ? 1 : consumeNext ? 3 : 4;
                EmitMapInstruction(
                    true,
                    0,
                    1,
                    live,
                    plan.Replacements.Count,
                    1,
                    XRegisterTag,
                    frame ? YRegisterTag : XRegisterTag
                );
                foreach (var (keyAtom, value) in plan.Replacements)
                {
                    owner.LiteralOperand(keyAtom);
                    if (value is null)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.LiteralOperand(value);
                    }
                }

                if (frame)
                {
                    ReloadOutgoingY(0, 0);
                }
                else
                {
                    owner.MoveToX0(XRegisterTag, consumeNext ? 2 : 3);
                }

                EmitTailLocal(target, 2, frame ? 2 : null);
            }
        }

        private bool TryEmitMapTransitionPaths(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitSelfTupleArgument(function) || TryEmitKnownMapThreshold(function),
                2 => TryEmitProjectedCallback(function),
                3 => TryEmitRemoveTransition(function) || TryEmitMapTransitionDispatch(function)
                    || TryEmitMapEntryTransition(function),
                _ => false
            };
        }

        private bool TryEmitSelfTupleArgument(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Arguments: [
                        var first, Expr.Tuple
                        {
                            Items: [var marker, Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, Expr.Variable value]
                        }, var last]
                    } call
                }] || input.Name != value.Name || IsWildcard(input) || !owner.ResolvesErlangBif(self)
                || !TryResolveOrdinaryCallTarget(call, out _) || !TryFoldSourceConstant(first, out var receiver)
                || !TryFoldSourceConstant(marker, out var tag) || !TryFoldSourceConstant(last, out var option))
            {
                return false;
            }

            EmitOwnedRecordHeap(4, 1);
            EmitReceiverSelf(1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(option, 2);
            owner.EmitConstant(receiver, 0);
            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitProjectedCallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple,
                        Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Fun { SelfName: null } closure },
                            Expr.Tuple
                        {
                            Items: [var normal, Expr.Call { Arguments: [Expr.Variable callback, Expr.Variable argument] } call]
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [_, Pattern.Variable other],
                    Body: Expr.Tuple { Items: [var fallback, Expr.Variable retained] }
                } otherwise]
                || !DistinctBindings(state, binding) || callback.Name != binding.Name || argument.Name != state.Name
                || other.Name != retained.Name || IsWildcard(other) || !HasUnconditionalParameters(otherwise)
                || !TryResolveOrdinaryCallTarget(call, out _) || !TryFoldSourceConstant(normal, out var resultTag)
                || !TryFoldSourceConstant(fallback, out var otherTag))
            {
                return false;
            }

            var outer = new Dictionary<string, Term>(StringComparer.Ordinal) { [state.Name] = Nil.Value };
            var tests = new List<(int Position, Term Literal)>();
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is Pattern.Literal literal)
                {
                    tests.Add((index, literal.Value));
                }
                else if (tuple.Items[index] is not Pattern.Variable field
                    || !IsWildcard(field) && (field.Name == binding.Name || !outer.TryAdd(field.Name, Nil.Value)))
                {
                    return false;
                }
            }

            if (ClosureCaptures.Capture(closure, outer).Keys.ToArray() is not [var name] || name == state.Name)
            {
                return false;
            }

            int position = tuple.Items.ToList().FindIndex(item => item is Pattern.Variable variable && variable.Name == name);
            int skip = Label();
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                tag,
                skip
            );
            foreach (var (index, literal) in tests)
            {
                owner.EmitTuplePart(0, index, 2);
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(literal);
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(1, 2, 1);
            owner.EmitTuplePart(0, position, 0);
            EmitGeneralClosure(closure, heapChecked: true, captureRegisters: new Dictionary<string, int> { [name] = 0 });
            EmitBranchCall(call, location);
            EmitMapResultPair(resultTag, 0, 0);
            Mark(skip);
            EmitMapResultPair(otherTag, 1, null);

            return true;
        }

        private void EmitMapResultPair(Term tag, int value, int? slots)
        {
            EmitOwnedRecordHeap(3, value + 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, value);
            if (slots is int frame)
            {
                owner.EmitFrameReturn(frame);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }
        }

        private bool ReadMapThreshold(FunctionDefinition function, out Expr.Call size, out long threshold)
        {
            size = null!;
            threshold = 0;
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable map],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater,
                        Left: Expr.Call { Function: AutoImportNames.MapSize, Arguments: [Expr.Variable input] } measure,
                        Right: Expr.Literal { Value: Integer limit }
                    }
                }] || input.Name != map.Name || IsWildcard(map) || !owner.ResolvesErlangBif(measure)
                || limit.Value.Sign < 0 || limit.Value >= OtpSizeUpperBound)
            {
                return false;
            }

            size = measure;
            threshold = (long)limit.Value + 1;

            return true;
        }

        private bool TryEmitKnownMapThreshold(FunctionDefinition function)
        {
            if (!ReadMapThreshold(function, out var size, out long bound)
                || !HasOnlyLocalCalls(function, 1, IsKnownMapInput))
            {
                return false;
            }

            owner.EmitCallLine(size, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
            owner.EmitTypedRegister(0, MapTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                OtpSizeUpperBound
            );
            owner.LiteralOperand(new Integer(bound));
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;

            bool IsKnownMapInput(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments is not [Expr.Variable argument])
                {
                    return false;
                }

                // Match the use by identity, with no intervening scopes.
                // A successful get/3 checks its map even when the key is absent.
                foreach (var clause in caller.Clauses)
                {
                    if (clause.Body is not Expr.Case { Value: Expr.Call select } decision)
                    {
                        continue;
                    }

                    foreach (var arm in decision.Clauses)
                    {
                        var statements = arm.Body is Expr.Sequence sequence ? sequence.Items : [arm.Body];
                        bool isMap = select is
                        {
                            IsCoreMapDefault: true, DynamicRemote: false,
                            Arguments: [_, Expr.Variable source, _]
                        } && source.Name == argument.Name;
                        foreach (var item in statements)
                        {
                            if (item is Expr.Case inner && ReferenceEquals(call, inner.Value)
                                || item is Expr.Tuple { Items: [var head, _] } && ReferenceEquals(call, head))
                            {
                                return isMap;
                            }

                            if (item is Expr.Match
                                {
                                    Pattern: Pattern.Variable variable,
                                    Value: Expr.Call
                                    {
                                        Module: MapModuleNames.Module, Function: MapModuleNames.Remove,
                                        DynamicRemote: false, Arguments.Count: 2
                                    }
                                } && variable.Name == argument.Name)
                            {
                                isMap = true;
                            }
                        }
                    }
                }

                return false;
            }
        }

        private bool IsTotalMapPredicate(Expr.Call predicate, Pattern.Variable argument) =>
            predicate is { Module: null, DynamicRemote: false } && MatchesVariables(predicate.Arguments, argument)
            && !owner.IsDeclaredNative((predicate.Function, 1))
            && localFunctions.TryGetValue((predicate.Function, 1), out var target) && !target.IsInlineFailure
            && ReadMapThreshold(target, out _, out _);

        private sealed record RemovalPlan(
            Expr.Call Remove,
            Expr.Call Test,
            Expr.Call Effect,
            Term Option,
            Term? Direct,
            Term? Changed
        );

        private RemovalPlan? ReadRemoval(
            IReadOnlyList<Expr> body,
            Pattern.Variable context,
            Pattern.Variable map,
            Pattern.Variable key,
            Pattern.Variable? prior = null
        )
        {
            if (body is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable result,
                    Value: Expr.Call
                    {
                        Module: MapModuleNames.Module, Function: MapModuleNames.Remove, DynamicRemote: false
                    } remove
                },
                Expr.Case { Value: Expr.Call test } decision]
                || !DistinctBindings(
                    context,
                    map,
                    key,
                    result
                ) || result.Name == prior?.Name || !MatchesVariables(remove.Arguments, key, map)
                || !IsTotalMapPredicate(test, result) || !ReadBooleanBranches(decision, out var yes, out var no)
                || no is not Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.Variable input, var arg] } effect, var last] }
                || input.Name != context.Name || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryFoldSourceConstant(arg, out var option))
            {
                return null;
            }

            if (prior is null && IsResult(yes) && IsResult(last))
            {
                return new(
                    remove,
                    test,
                    effect,
                    option,
                    null,
                    null
                );
            }

            return prior is not null
                && yes is Expr.Tuple { Items: [var left, var a] } && IsResult(a)
                && last is Expr.Tuple { Items: [var right, var b] } && IsResult(b)
                && TryFoldSourceConstant(left, out var first) && TryFoldSourceConstant(right, out var second)
                ? new(
                    remove,
                    test,
                    effect,
                    option,
                    first,
                    second
                ) : null;

            bool IsResult(Expr expression) => expression is Expr.Variable value && value.Name == result.Name;
        }

        private bool TryEmitRemoveTransition(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable context, Pattern.Variable map, Pattern.Variable key],
                    Body: Expr.Case { Value: Expr.Call { Function: AutoImportNames.IsMapKey } check } decision
                }] || !DistinctBindings(context, map, key) || !owner.ResolvesErlangBif(check)
                || !MatchesVariables(check.Arguments, key, map)
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || no is not Expr.Variable unchanged || unchanged.Name != map.Name
                || yes is not Expr.Sequence body
                || ReadRemoval(
                    body.Items,
                    context,
                    map,
                    key
                ) is not { } plan)
            {
                return false;
            }

            int absent = Label();
            owner.EmitCallLine(check, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, check.Function, 2));
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            owner.EmitAtomTest(3, ErlangBooleanAtoms.True, absent);
            EmitFrameAllocation(3, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitRemoval(plan, 2, CallLocation(check, location));
            Mark(absent);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitRemoval(RemovalPlan plan, int frame, BeamSourceLocation previous)
        {
            int changed = Label();
            int savedMap = frame - 2;
            var current = EmitBranchCall(plan.Remove, previous);
            SaveOutgoingX(0, savedMap);
            current = EmitBranchCall(plan.Test, current);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, changed);
            Finish(plan.Direct, savedMap, frame);
            Mark(changed);
            owner.EmitConstant(plan.Option, 1);
            ReloadOutgoingY(frame - 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                savedMap,
                YRegisterTag,
                frame - 1
            );
            EmitRangeTrim(frame - 1, 1);
            EmitBranchCall(plan.Effect, current);
            Finish(plan.Changed, 0, 1);

            void Finish(Term? tag, int slot, int slots)
            {
                if (tag is null)
                {
                    ReloadOutgoingY(slot, 0);
                }
                else
                {
                    EmitOwnedRecordHeap(3, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(tag);
                    owner.Operand(YRegisterTag, slot);
                }

                owner.EmitFrameReturn(slots);
            }
        }

        private sealed record EntryInsertion(
            Expr.Call Producer,
            Term Argument,
            Expr.Call Test,
            Expr.Call Effect,
            Term Option,
            Term DirectTag,
            Term DirectValue,
            Term ChangedTag,
            Term ChangedValue
        );

        private EntryInsertion? ReadEntryInsertion(
            Expr body,
            Pattern.Variable context,
            Pattern.Variable map,
            Pattern.Variable key
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable value,
                        Value: Expr.Call { Arguments: [var argument, Expr.Variable id] } producer
                    },
                        Expr.Case { Value: Expr.Call test } decision]
                }
                || !DistinctBindings(
                    context,
                    map,
                    key,
                    value
                ) || id.Name != key.Name || !TryFoldSourceConstant(argument, out var parameter)
                || !TryResolveOrdinaryCallTarget(producer, out _) || !IsTotalMapPredicate(test, map)
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || no is not Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.Variable resource, var arg] } effect, var result] }
                || resource.Name != context.Name || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryFoldSourceConstant(arg, out var option)
                || ReadInsert(yes, value) is not { } direct || ReadInsert(result, value) is not { } changed)
            {
                return null;
            }

            return new(
                producer,
                parameter,
                test,
                effect,
                option,
                direct.Tag,
                direct.Initial,
                changed.Tag,
                changed.Initial
            );

            (Term Tag, Term Initial)? ReadInsert(Expr expression, Pattern.Variable expected) =>
                expression is Expr.Tuple
                {
                    Items: [var wrapper, Expr.Map
                    {
                        Base: Expr.Variable original, Fields: [
                        {
                            Exact: false, Key: Expr.Variable slot,
                            Value: Expr.Tuple { Items: [var initial, Expr.Variable supplied] }
                        }]
                    }]
                }
                && original.Name == map.Name && slot.Name == key.Name && supplied.Name == expected.Name
                && TryFoldSourceConstant(wrapper, out var tag) && TryFoldSourceConstant(initial, out var constant)
                    ? (tag, constant) : null;
        }

        private void EmitEntryInsertion(EntryInsertion create, BeamSourceLocation previous)
        {
            int changed = Label();
            EmitBranchFrame(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(create.Argument, 0);
            var current = EmitBranchCall(create.Producer, previous);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 0);
            current = EmitBranchCall(create.Test, current);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, changed);
            Insert(
                create.DirectTag,
                create.DirectValue,
                0,
                1,
                4
            );
            Mark(changed);
            owner.EmitConstant(create.Option, 1);
            ReloadOutgoingY(3, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(1, 3);
            EmitBranchCall(create.Effect, current);
            Insert(
                create.ChangedTag,
                create.ChangedValue,
                2,
                0,
                3
            );

            void Insert(
                Term tag,
                Term initial,
                int value,
                int key,
                int slots
            )
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(initial);
                owner.Operand(YRegisterTag, value);
                EmitMapInstruction(
                    false,
                    0,
                    key + 1,
                    1,
                    1,
                    sourceTag: YRegisterTag
                );
                owner.Operand(YRegisterTag, key);
                owner.Operand(XRegisterTag, 0);
                EmitMapResultPair(tag, 0, slots);
            }
        }

        private bool TryEmitMapEntryTransition(FunctionDefinition function)
        {
            if (!owner.CoreMapCallsEnabled || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable context, Pattern.Variable map, Pattern.Variable key],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            DynamicRemote: false, Module: MapModuleNames.Module, Function: MapModuleNames.Get,
                            IsCoreMapDefault: true, Arguments: [Expr.Variable id, Expr.Variable source, Expr.Literal { Value: Atom absent }]
                        } select,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom sentinel }], Body: var onMissing },
                        ..,
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable amount, Pattern.Variable data] }],
                            Body: Expr.Tuple
                            {
                                Items: [var wrapper, Expr.Map
                                {
                                    Base: Expr.Variable updated, Fields: [
                                        {
                                            Exact: false, Key: Expr.Variable slot, Value: Expr.Tuple
                                            {
                                                Items: [Expr.Binary
                                                {
                                                    Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                                    Left: Expr.Variable counter
                                                } arithmetic, Expr.Variable rest]
                                            }
                                        }]
                                }]
                            }
                        }]
                    } decision
                }]
                || !DistinctBindings(
                    context,
                    map,
                    key,
                    amount,
                    data
                ) || key.Name != id.Name || source.Name != map.Name || !absent.Equals(sentinel)
                || updated.Name != map.Name || slot.Name != key.Name || counter.Name != amount.Name || rest.Name != data.Name
                || !TryFoldSourceConstant(arithmetic.Right, out var delta) || delta is not Integer
                || !TryFoldSourceConstant(wrapper, out var tag))
            {
                return false;
            }

            EntryInsertion? create = null;
            Expr.Call? missing = null;
            Expr.Call? release = null;
            RemovalPlan? removal = null;
            Term? options = null;
            Term? final = null;
            if (decision.Clauses.Count == 2)
            {
                create = ReadEntryInsertion(
                    onMissing,
                    context,
                    map,
                    key
                );
                if (create is null)
                {
                    return false;
                }
            }
            else if (decision.Clauses is [_,
            {
                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: var minimum }, Pattern.Variable payload] }],
                Body: Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.Variable raw, var config] } cleanup, ..] } body
            }, _]
                && DistinctBindings(
                    context,
                    map,
                    key,
                    payload
                ) && raw.Name == payload.Name && TryResolveOrdinaryCallTarget(cleanup, out _)
                && TryFoldSourceConstant(config, out options)
                && onMissing is Expr.Tuple { Items: [Expr.Call check, Expr.Variable original] }
                && original.Name == map.Name && MatchesVariables(check.Arguments, map) && TryResolveOrdinaryCallTarget(check, out _)
                && ReadRemoval(
                    body.Items.Skip(1).ToArray(),
                    context,
                    map,
                    key,
                    payload
                ) is { } removed)
            {
                final = minimum;
                missing = check;
                release = cleanup;
                removal = removed;
            }
            else
            {
                return false;
            }

            // The default expression is an atom, so no eager effects are lost.
            // Wrong arity and unexpected values still carry the unmodified
            // lookup result to case_end. A missing key joins the sentinel arm.
            int nonTuple = Label();
            int onDefault = Label();
            int invalid = Label();
            int unmatched = Label();
            EmitMapTypeTest(1, invalid);
            owner.Op(GetMapElements, LabelTag, onDefault);
            owner.EmitTypedRegister(1, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsTuple, LabelTag, nonTuple);
            owner.Operand(XRegisterTag, 3);
            owner.Op(TestArity, LabelTag, unmatched);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            int number = removal is null ? 0 : 4;
            owner.EmitTuplePart(3, 0, number);
            if (removal is not null)
            {
                int change = Label();
                owner.EmitTuplePart(3, 1, 3);
                owner.Op(ExactEqualTest, LabelTag, change);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(final!);
                EmitFrameAllocation(4, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                owner.EmitConstant(options!, 1);
                owner.MoveToX0(XRegisterTag, 3);
                var previous = EmitBranchCall(release!, location);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitFrameInitialization(0, 2);
                EmitRemoval(removal, 3, previous);
                Mark(change);
            }

            var at = location;
            owner.EmitArithmeticLine(arithmetic.SourceLine, ref at);
            EmitCheckedArithmetic(arithmetic.Operator, number == 0 ? 4 : 5);
            owner.Operand(XRegisterTag, number);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(3, 4);
            if (removal is null)
            {
                owner.EmitTuplePart(3, 1, 3);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            EmitMapInstruction(
                false,
                0,
                1,
                3,
                1
            );
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitMapResultPair(tag, 0, null);

            Mark(nonTuple);
            owner.EmitAtomTest(3, absent.Name, unmatched);
            Mark(onDefault);
            if (create is not null)
            {
                EmitEntryInsertion(create, location);
            }
            else
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(missing!, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(invalid);
            EmitBadMapTuple(1);
            owner.EmitLine(default);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            Mark(unmatched);
            owner.EmitLine(CallLocation(select, location));
            owner.Op(CaseEnd, XRegisterTag, 3);

            return true;
        }

        private sealed record MapReplyPlan(
            Expr.Call Lookup,
            Expr.Call Transition,
            Expr.Map Update,
            Term Tag
        );

        private bool TryEmitMapTransitionDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [_, _, Pattern.Variable state],
                    Body: Expr.Tuple { Items: [var defaultTag, var defaultValue, Expr.Variable retained] }
                } fallback] || !HasUnconditionalParameters(fallback) || IsWildcard(state) || retained.Name != state.Name
                || !TryFoldSourceConstant(defaultTag, out var marker) || !TryFoldSourceConstant(defaultValue, out var rejected))
            {
                return false;
            }

            var choices = new SortedDictionary<Atom, MapReplyPlan>(AtomDispatchOrder);
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                            Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable input, Pattern.Literal { Value: Atom selector }] },
                            Pattern.Variable ignored, Pattern.Variable original],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Variable answer, Pattern.Variable changed] },
                                Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [
                                            Expr.Variable id, Expr.Call { Function: AutoImportNames.MapGet } lookup,
                                            Expr.Variable value]
                                } transition
                            },
                                Expr.Tuple
                            {
                                Items: [var header, Expr.Variable reply, Expr.Map
                                {
                                    Base: Expr.Variable source, FailureSourceLine: > 0,
                                    Fields: [{ Exact: true, Key: Expr.Variable field, Value: Expr.Variable result }]
                                } update]
                            }]
                        }
                    } || !DistinctBindings(
                        key,
                        input,
                        original,
                        answer,
                        changed
                    ) || !HasUnconditionalParameters(clause with { Patterns = [key, input, ignored, original, answer, changed] })
                    || key.Name != id.Name || input.Name != value.Name || !MatchesVariables(lookup.Arguments, key, original)
                    || !owner.ResolvesErlangBif(lookup) || !entries.ContainsKey((transition.Function, 3))
                    || owner.IsDeclaredNative((transition.Function, 3))
                    || !localFunctions.TryGetValue((transition.Function, 3), out var target)
                    || target.IsInlineFailure || !target.Clauses.All(item => HasPairExits(item.Body))
                    || !ReturnsTuple(
                        transition,
                        2,
                        [],
                        exact: true
                    ) || reply.Name != answer.Name || source.Name != original.Name || field.Name != key.Name
                    || result.Name != changed.Name || !TryFoldSourceConstant(header, out var tag)
                    || !choices.TryAdd(selector, new(
                        lookup,
                        transition,
                        update,
                        tag
                    )))
                {
                    return false;
                }
            }

            var arms = choices.Reverse().Select(item => (Selector: item.Key, Plan: item.Value, Label: Label())).ToArray();
            int otherwise = Label();
            owner.EmitTupleCheck(0, 3, otherwise);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitMembershipSelect(
                0,
                otherwise,
                arms.Reverse().Select(item => ((Term)item.Selector, item.Label))
            );

            foreach (var arm in arms)
            {
                Mark(arm.Label);
                var plan = arm.Plan;
                // A successful map_get proves both the map and the exact key.
                // Keep the lookup ahead of the local call and outside the frame.
                owner.EmitCallLine(plan.Lookup, location);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Lookup.Function, 2));
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(4, 2);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(2, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    2
                );
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var previous = EmitBranchCall(plan.Transition, CallLocation(plan.Lookup, location));
                owner.EmitTuplePart(0, 1, 1);
                var at = new BeamSourceLocation(plan.Update.FailureSourceFile ?? location.File, plan.Update.FailureSourceLine);
                if (at != previous)
                {
                    owner.EmitLine(at);
                }

                EmitMapInstruction(
                    true,
                    0,
                    1,
                    2,
                    1,
                    destination: 1,
                    sourceTag: YRegisterTag
                );
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(4, 2);
                owner.EmitTuplePart(0, 0, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(plan.Tag);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitFrameReturn(2);
            }

            Mark(otherwise);
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(marker);
            owner.LiteralOperand(rejected);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;

            // Keep a badmatch when a dynamic or replaceable nested callee
            // could supply the result, even if some other arms have a pair.
            static bool HasPairExits(Expr expression) => expression switch
            {
                Expr.Sequence { Items.Count: > 0 } body => HasPairExits(body.Items[^1]),
                Expr.Case decision => decision.Clauses.All(branch => HasPairExits(branch.Body)),
                Expr.Tuple { Items.Count: 2 } => true,
                _ => false
            };
        }

        private static readonly IComparer<Atom> MapKeyOrder =
            Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true));

        private bool TryEmitCheckedMapCalls(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [AliasPattern { Left: MapPattern map, Right: Pattern.Variable state }],
                    Body: Expr.Sequence
                    {
                        Items: [_, .., Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned]
                        }]
                    } sequence
                }] || !DistinctBindings(state) || returned.Name != state.Name
                || ReadAtomMapFields(map) is not { Length: > 0 } fields
                || fields.Any(field => field.Variable.Name != VariableScopeNames.Wildcard)
                || ReadStateCalls(sequence) is not { } calls || calls.Any(call => call.Expected is null))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            EmitMapTest(0, info);
            owner.Op(HasMapFields, LabelTag, info);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Length);
            foreach (var field in fields)
            {
                owner.LiteralOperand(field.Key);
            }

            owner.Op(Allocate, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            int[] failures = calls.Select(_ => Label()).Reverse().ToArray();
            var previous = location;
            var checkLocations = new BeamSourceLocation[calls.Count];
            for (int index = 0; index < calls.Count; index++)
            {
                var (call, arguments, check, expected) = calls[index];
                owner.EmitIndependentCallMoves(arguments);
                owner.EmitCallLine(call, previous);
                previous = CallLocation(call, previous);
                Call(call.Module, call.Function, arguments.Count);
                owner.EmitAtomTest(0, expected!.Name, failures[index]);
                checkLocations[index] = check!.SourceLine == 0 ? previous : new(check.PreprocessorFile, check.SourceLine);
            }

            EmitStateResult(
                tag,
                YRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            for (int index = failures.Length - 1; index >= 0; index--)
            {
                Mark(failures[index]);
                if (checkLocations[index] != previous)
                {
                    owner.EmitLine(checkLocations[index]);
                    previous = checkLocations[index];
                }
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }

        private bool TryEmitMapGuardedSend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable selector, AliasPattern { Left: MapPattern map, Right: Pattern.Variable state }],
                    Guard: Expr.Binary { Operator: ErlangOperators.OrElse, Left: var first, Right: var second },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable recipient, Right: Expr.Tuple
                            {
                                Items: [Expr.Variable payload, Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom messageTag }, Expr.Variable selected]
                                }]
                            }
                        } send,
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable ignored, Pattern.Variable fallbackState],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom fallbackTag }, Expr.Variable fallbackReturn] }
                }
            ] || !DistinctBindings(selector, state) || selected.Name != selector.Name || returned.Name != state.Name
                || !DistinctBindings(fallbackState) || ignored.Name == fallbackState.Name || fallbackReturn.Name != fallbackState.Name
                || !tag.Equals(fallbackTag) || ReadAtomMapFields(map) is not { Length: 2 } fields
                || !DistinctBindings(
                    selector,
                    state,
                    fields[0].Variable,
                    fields[1].Variable
                )
                || recipient.Name == payload.Name || !fields.Any(field => field.Variable.Name == recipient.Name)
                || !fields.Any(field => field.Variable.Name == payload.Name)
                || ReadSelectorAtom(first, selector) is not { } firstAtom
                || ReadSelectorAtom(second, selector) is not { } secondAtom || firstAtom.Equals(secondAtom))
            {
                return false;
            }

            int selectedLabel = Label();
            int fallback = Label();
            EmitMapTest(1, fallback);
            owner.Op(GetMapElements, LabelTag, fallback);
            owner.EmitTypedRegister(1, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Length * 2);
            foreach (var field in fields.Reverse())
            {
                owner.LiteralOperand(field.Key);
                owner.Operand(XRegisterTag, field.Variable.Name == recipient.Name ? 2 : 3);
            }

            Atom[] keys = [firstAtom, secondAtom];
            Array.Sort(keys, MapKeyOrder);
            owner.EmitAtomSelection(
                0,
                fallback,
                keys[0].Name,
                selectedLabel,
                keys[1].Name,
                selectedLabel
            );
            Mark(selectedLabel);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 6);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(messageTag.Name)), (XRegisterTag, 0));
            owner.EmitTagMatchTuple(1, (XRegisterTag, 3), (XRegisterTag, 0));
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var previous = location;
            owner.EmitArithmeticLine(send.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
            EmitStateResult(
                tag,
                YRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);

            Mark(fallback);
            EmitStateResult(
                tag,
                XRegisterTag,
                1,
                2
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitMapTest(int register, int failure)
        {
            owner.Op(IsMap, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
        }

        private static (Atom Key, Pattern.Variable Variable)[]? ReadAtomMapFields(MapPattern map)
        {
            var fields = new Dictionary<Atom, Pattern.Variable>();
            foreach (MapPatternField field in map.Fields)
            {
                if (field is not { Key: Expr.Literal { Value: Atom key }, Value: Pattern.Variable variable }
                    || !fields.TryAdd(key, variable))
                {
                    return null;
                }
            }

            return fields.OrderBy(pair => pair.Key, MapKeyOrder).Select(pair => (pair.Key, pair.Value)).ToArray();
        }

        private static Atom? ReadSelectorAtom(Expr guard, Pattern.Variable selector) =>
            guard is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual,
                Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom atom }
            } && tested.Name == selector.Name
                ? atom
                : null;
    }
}
