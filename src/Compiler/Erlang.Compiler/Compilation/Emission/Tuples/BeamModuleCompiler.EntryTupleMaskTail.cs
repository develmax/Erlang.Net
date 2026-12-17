using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        // Disjoint literal heads share the function failure edge. OTP walks
        // the ordered switch successors in reverse when laying out their bodies.
        private bool TryEmitRecordValueTable(FunctionDefinition function)
        {
            int input = function.Arity - 1;
            if (input < 1 || function.Clauses.Count < 2 || function.Clauses.Any(c => c.Guard is not null
                || c.Body is not Expr.RecordConstruction { Wildcard: null } || c.Patterns[^1] is not Pattern.Literal { Value: Atom }))
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, EntryConstructedArgument>(MapKeyOrder);
            foreach (var clause in function.Clauses)
            {
                var fields = clause.Patterns.Take(input).OfType<Pattern.Variable>().ToArray();
                if (fields.Length != input || !DistinctBindings(fields)
                    || ReadEntryConstructedArgument(RecordExpressions.Create((Expr.RecordConstruction)clause.Body), 0,
                        fields.Select(f => f.Name).ToArray()) is not { IsTuple: true } plan
                    || !arms.TryAdd((Atom)((Pattern.Literal)clause.Patterns[^1]).Value, plan))
                {
                    return false;
                }
            }

            int type = ReadAtomEntryType(function, input);
            if (type != AtomTypeBits)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            var labels = arms.Keys.Reverse().ToDictionary(key => key, _ => Label());
            owner.EmitMembershipSelect(
                input,
                failure,
                arms.Keys.Select(key => ((Term)key, labels[key])),
                type
            );
            foreach (var (key, plan) in arms.Reverse())
            {
                Mark(labels[key]);
                EmitOwnedRecordHeap(plan.HeapWords, input);
                EmitEntryConstruction(plan);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }


        private bool TryEmitConvertedSearch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable key, Pattern.Variable kind],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso } lists,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable normalized, Value: Expr.Call { Arguments: [Expr.Variable input] } normalize },
                        Expr.Case choice]
                    }
                },
                {
                    Patterns: [Pattern.Variable text, Pattern.Variable type],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso } atoms,
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Call
                        {
                            Function: AutoImportNames.AtomToList,
                            DynamicRemote: false, Arguments: [Expr.Variable name]
                        } convert, Expr.Variable retained]
                    } forward
                },
                { Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable], Guard: null, Body: var fallback } last]
                || !HasUnconditionalParameters(last) || !DistinctBindings(key, kind, normalized) || !DistinctBindings(text, type)
                || !ReadsGuardArgument(lists.Left, AutoImportNames.IsList, key) || !ReadsGuardArgument(lists.Right, AutoImportNames.IsAtom, kind)
                || !ReadsGuardArgument(atoms.Left, AutoImportNames.IsAtom, text) || !ReadsGuardArgument(atoms.Right, AutoImportNames.IsAtom, type)
                || input.Name != key.Name || name.Name != text.Name || retained.Name != type.Name
                || !TryResolveOrdinaryCallTarget(normalize, out _) || !TryResolveOrdinaryCallTarget(forward, out _)
                || !owner.ResolvesErlangBif(convert) || !TryFoldSourceConstant(fallback, out var invalid))
            {
                return false;
            }

            var alternatives = new List<(Expr.Call Call, Term Key, Atom Miss, int Type)>();
            Atom? wrapper = null;
            Expr current = choice;
            while (current is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable lookup, Expr.Variable mode, Expr.Literal option] } call,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom miss }], Body: var next },
                    { Guard: null, Patterns: [Pattern.Variable found], Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable reply] } }]
                })
            {
                if (!DistinctBindings(
                    key,
                    kind,
                    normalized,
                    found
                ) || lookup.Name != normalized.Name || mode.Name != kind.Name
                    || found.Name != reply.Name || wrapper is not null && !wrapper.Equals(tag) || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }
                wrapper = tag;
                alternatives.Add((call, option.Value, miss, ReadCallResultUnion(call)));
                current = next;
            }
            if (wrapper is null || alternatives.Count < 2 || !TryFoldSourceConstant(current, out var absent))
            {
                return false;
            }

            int success = Label();
            int tryAtom = Label();
            int reject = Label();
            owner.Op(IsList, LabelTag, tryAtom);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsAtom, LabelTag, reject);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(normalize, location);
            SaveOutgoingX(0, 0);
            for (int i = 0; i < alternatives.Count; i++)
            {
                var attempt = alternatives[i];
                ReloadOutgoingY(1, 1);
                owner.EmitConstant(attempt.Key, 2);
                if (i > 0)
                {
                    ReloadOutgoingY(0, 0);
                }
                if (i == alternatives.Count - 1)
                {
                    EmitFrameInitialization(0, 2);
                }
                at = EmitBranchCall(attempt.Call, at);
                owner.Op(ExactEqualTest, LabelTag, success);
                if (attempt.Type == 0)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.EmitTypedRegister(0, attempt.Type);
                }
                owner.LiteralOperand(attempt.Miss);
            }

            owner.EmitConstant(absent, 0);
            owner.EmitFrameReturn(2);
            Mark(success);
            EmitOwnedRecordHeap(3, 1);
            EmitResultWrapper(wrapper, XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(tryAtom);
            owner.Op(IsAtom, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsAtom, LabelTag, reject);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            at = EmitBranchCall(convert, location);
            ReloadOutgoingY(0, 1);
            EmitBranchTail(forward, 1, at);
            Mark(reject);
            owner.EmitConstant(invalid, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // Keep the full result until both list tails and the tuple arity have
        // been checked. A malformed singleton must reach case_end with X0 intact.
        private bool TryEmitSingletonRow(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b, Pattern.Variable table],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [] } prepare,
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable source, Expr.Tuple
                                {
                                    Items: [Expr.Variable tag, Expr.Variable item]
                                }]
                            } query, Clauses: [
                            { Guard: null, Patterns: [Pattern.List { Items: [], Tail: null }], Body: Expr.Literal none },
                            {
                                Guard: null, Patterns: [Pattern.List { Items: [Pattern.Tuple { Items: var fields }], Tail: null }],
                                Body: Expr.Call { Arguments: [Expr.Variable primary, var data, Expr.Variable others, Expr.Variable kind] } tail
                            }]
                        } decision]
                    }
                }] || source.Name != table.Name || tag.Name != b.Name || item.Name != a.Name || kind.Name != b.Name
                || fields.Count is not (2 or 3) || !IsWildcard(fields[0])
                || fields[^1] is not Pattern.List { Items: [Pattern.Variable first], Tail: Pattern.Variable rest }
                || !DistinctBindings(
                    a,
                    b,
                    table,
                    first,
                    rest
                ) || primary.Name != first.Name || others.Name != rest.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(query, out _)
                || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return false;
            }

            bool retained = fields.Count == 2;
            if (retained ? data is not Expr.List { Items: [Expr.Variable key], Tail: null } || key.Name != a.Name
                : fields[1] is not Pattern.Variable value || !DistinctBindings(
                    a,
                    b,
                    table,
                    first,
                    rest,
                    value
                )
                    || data is not Expr.Variable copy || copy.Name != value.Name)
            {
                return false;
            }

            int empty = Label();
            int failed = Label();
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var at = EmitBranchCall(prepare, location);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 1), (YRegisterTag, 2));
            ReloadOutgoingY(0, 0);
            if (retained)
            {
                EmitFrameInitialization(0, 1);
            }
            else
            {
                EmitFrameInitialization(2, 3, 0);
            }
            at = EmitBranchCall(query, at);
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitTupleArityGuard(1, fields.Count, failed);
            int list = retained ? 1 : 3;
            int head = retained ? 3 : 4;
            owner.EmitTuplePart(1, fields.Count - 1, list);
            owner.EmitNonemptyList(list, failed);
            owner.EmitListParts(
                list,
                XRegisterTag,
                head,
                XRegisterTag,
                list
            );
            owner.EmitNilTest(XRegisterTag, 2, failed);
            if (retained)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 4);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    list,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    0
                );
                ReloadOutgoingY(1, 3);
            }
            else
            {
                owner.EmitTuplePart(1, 1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    list,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(1, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    0
                );
            }
            EmitBranchTail(tail, 3, at);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failed);
            owner.EmitConstant(none.Value, 0);
            owner.EmitFrameReturn(3);
            Mark(failed);
            EmitCaseEnd(CaseSourceLocation(decision) == at ? null : CaseSourceLocation(decision));

            return true;
        }


        private bool TryEmitGuardedLookupPaths(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitTupleAndTextChoices(function),
                2 => TryEmitConvertedSearch(function),
                3 => TryEmitSingletonRow(function) || TryEmitRecordValueTable(function),
                _ => TryEmitRecordValueTable(function)
            };
        }

        private bool ReadsGuardArgument(Expr? expression, string test, Pattern.Variable input) =>
            expression is Expr.Call { Arguments: [Expr.Variable argument], DynamicRemote: false } guard
            && guard.Function == test && owner.ResolvesErlangBif(guard) && argument.Name == input.Name && !IsWildcard(input);

        // Disjoint tuple arities can share the same failure continuation. The
        // atom path converts only after the proper-list guard has failed.
        private bool TryEmitTupleAndTextChoices(FunctionDefinition function)
        {
            if (function.Clauses is not [..,
                { Patterns: [Pattern.Variable list], Guard: var listGuard, Body: var action },
                {
                    Patterns: [Pattern.Variable atom], Guard: var atomGuard,
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Call
                        {
                            Function: AutoImportNames.AtomToList, DynamicRemote: false,
                            Arguments: [Expr.Variable text]
                        } convert]
                    } forward
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var fallback }]
                || !ReadsGuardArgument(listGuard, AutoImportNames.IsList, list)
                || !ReadsGuardArgument(atomGuard, AutoImportNames.IsAtom, atom)
                || text.Name != atom.Name || !owner.ResolvesErlangBif(convert)
                || !TryResolveOrdinaryCallTarget(forward, out _) || !TryFoldSourceConstant(fallback, out var rejected))
            {
                return false;
            }

            var choices = new SortedDictionary<int, (EntryTupleMaskGuard Mask, Expr.Call Target, Term Key)>();
            foreach (var clause in function.Clauses.SkipLast(3))
            {
                if (clause.Patterns is not [AliasPattern alias] || !TryReadPatternAlias(alias, out var name, out var shape)
                    || shape is not Pattern.Tuple { Items.Count: >= 2 and < CoreAliasDepthLimit } tuple
                    || tuple.Items.Any(x => x is not Erlang.Pattern.Variable)
                    || clause.Guard is not { } condition || ReadZeroMask(condition) is not { } mask
                    || clause.Body is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg, Expr.Literal key] } call
                    || arg.Name != name.Name || !entries.ContainsKey((call.Function, 2)))
                {
                    return false;
                }

                var fields = tuple.Items.Cast<Pattern.Variable>().ToArray();
                if (!DistinctBindings([name, .. fields]) || !IsOrderedFold(mask.Input, fields, fields.Length - 1)
                    || !choices.TryAdd(fields.Length, (new(
                        [name],
                        fields,
                        0,
                        -1,
                        mask.Mask,
                        mask.Mask,
                        condition
                    ), call, key.Value)))
                {
                    return false;
                }
            }

            if (choices.Count == 1 || ReadTextChoice(action, list) is not { } emitList)
            {
                return false;
            }

            if (choices.Count > 1)
            {
                var labels = choices.Keys.Reverse().ToDictionary(k => k, _ => Label());
                int next = Label();
                owner.EmitTupleArityDispatch(next, choices.Keys.Select(k => (k, labels[k])).ToArray());
                foreach (var (arity, choice) in choices.Reverse())
                {
                    Mark(labels[arity]);
                    var previous = EmitEntryTupleMaskGuard(choice.Mask, next, arityChecked: true);
                    owner.EmitConstant(choice.Key, 1);
                    EmitRegisterTailTarget(choice.Target, 2, previous);
                }
                Mark(next);
            }

            var (invalid, failure) = emitList();
            owner.Op(IsAtom, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 0);
            EmitBranchTail(forward, 0, EmitBranchCall(convert, location));
            Mark(invalid);
            owner.EmitConstant(rejected, 0);
            owner.instructions.WriteByte(Return);
            failure?.Invoke();

            return true;
        }

        private Func<(int Invalid, Action? Failure)>? ReadTextChoice(Expr action, Pattern.Variable list)
        {
            if (action is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable arg] } parse,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable item] }],
                        Body: Expr.Call { Arguments: [Expr.Variable read] } tail
                    },
                    { Guard: null, Patterns: [Pattern.Variable other], Body: var fallback }]
                }
                && DistinctBindings(list, item) && other.Name != list.Name && arg.Name == list.Name && read.Name == item.Name
                && TryResolveOrdinaryCallTarget(parse, out _) && TryResolveOrdinaryCallTarget(tail, out _)
                && TryFoldSourceConstant(fallback, out var failed))
            {
                return () =>
                {
                    int mismatch = Label();
                    int next = Label();
                    owner.Op(IsList, LabelTag, next);
                    owner.Operand(XRegisterTag, 0);
                    EmitFrameAllocation(1, 0);
                    var at = EmitBranchCall(parse, location);
                    owner.EmitRecordTest(
                        mismatch,
                        XRegisterTag,
                        0,
                        tag,
                        2
                    );
                    owner.EmitTuplePart(0, 1, 0);
                    EmitBranchTail(tail, 0, at);
                    Mark(mismatch);
                    owner.EmitConstant(failed, 0);
                    owner.EmitFrameReturn(0);
                    Mark(next);

                    return (Label(), null);
                };
            }

            if (action is not Expr.Call
                {
                    Arguments: [Expr.Variable kept, Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal option] } lookup,
                        Clauses: [{ Guard: null, Patterns: [Pattern.Literal { Value: Atom a }], Body: Expr.Literal yes },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom b }], Body: Expr.Literal no }]
                    } decision]
                } join
                || kept.Name != list.Name || a.Equals(b) || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(join, out _))
            {
                return null;
            }

            return () =>
            {
                int left = Label();
                int right = Label();
                int common = Label();
                int next = Label();
                int invalid = Label();
                int failure = Label();
                owner.Op(IsList, LabelTag, next);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitConstant(option.Value, 0);
                var at = EmitBranchCall(lookup, location);
                owner.EmitMembershipSelect(0, failure, TermOrder.Compare(a, b, exact: true) < 0 ? [(a, left), (b, right)] : [(b, right), (a, left)]);
                Mark(left);
                owner.EmitConstant(yes.Value, 1);
                JumpTo(common);
                Mark(right);
                owner.EmitConstant(no.Value, 1);
                Mark(common);
                ReloadOutgoingY(0, 0);
                EmitBranchTail(join, 1, at);
                Mark(next);

                return (invalid, () =>
                {
                    Mark(failure);
                    EmitCaseEnd(CaseSourceLocation(decision));
                }
                );
            };
        }

        private sealed record EntryTupleMaskGuard(
            Pattern.Variable[] Parameters,
            Pattern.Variable[] Fields,
            int Tuple,
            int Scalar,
            Integer TupleMask,
            Integer ScalarMask,
            Expr FirstTest
        );

        private sealed record ProjectedMask(int Width, Integer Mask, Expr Test);

        // tuple_size(T) =:= N dominates all of these element/2 reads.
        // The first bor can still fail, and so can each new field.
        private ProjectedMask? ReadProjectedMask(Expr guard, string tuple)
        {
            if (guard is not Expr.Binary { Operator: ErlangOperators.AndAlso } both
                || ReadTupleArityGuard(both.Left) is not { Value: Expr.Variable read, Arity: var width }
                || read.Name != tuple || width is < 2 or >= FirstReservedXRegister
                || ReadZeroMask(both.Right) is not { } mask)
            {
                return null;
            }

            var expression = mask.Input;
            for (int i = width; i > 0; i--)
            {
                var part = expression;
                if (i > 1)
                {
                    if (expression is not Expr.Binary { Operator: ErlangOperators.BitwiseOr } merge)
                    {
                        return null;
                    }

                    expression = merge.Left;
                    part = merge.Right;
                }

                if (part is not Expr.Call
                    {
                        Function: AutoImportNames.Element,
                        Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable source]
                    } field || index.Value != i || source.Name != tuple || !owner.ResolvesErlangBif(field))
                {
                    return null;
                }
            }

            return new ProjectedMask(width, mask.Mask, both.Right);
        }

        private (ProjectedMask First, ProjectedMask Second, Integer? Scalar)? ReadMaskUnion(Expr guard, string tuple, string? scalar)
        {
            Integer? scalarMask = null;
            if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both
                && ReadZeroMask(both.Right) is { Input: Expr.Variable argument } mask && argument.Name == scalar)
            {
                scalarMask = mask.Mask;
                guard = both.Left;
            }

            if (guard is not Expr.Binary { Operator: ErlangOperators.OrElse } choice
                || ReadProjectedMask(choice.Left, tuple) is not { } first
                || ReadProjectedMask(choice.Right, tuple) is not { } second || first.Width == second.Width)
            {
                return null;
            }

            return (first, second, scalarMask);
        }

        private bool ReadMaskedPairResult(Clause clause, out Atom tag)
        {
            tag = null!;
            if (clause.Patterns is not [Pattern.Variable input, Pattern.Variable scalar] || !DistinctBindings(input, scalar))
            {
                return false;
            }

            if (clause.Body is Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.Tuple nested] }
                && MatchesVariables(nested.Items, input, scalar))
            {
                tag = key;

                return true;
            }

            if (clause.Body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable address, Value: Expr.Tuple value },
                Expr.Tuple { Items: [Expr.Literal { Value: Atom domain }, Expr.Variable resultName] }]
                }
                && DistinctBindings(input, scalar, address)
                && MatchesVariables(value.Items, input, scalar) && resultName.Name == address.Name)
            {
                tag = domain;

                return true;
            }

            if (clause.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable pair, Value: Expr.Tuple tuple },
                Expr.Match { Pattern: Pattern.Variable kind, Value: Expr.Literal { Value: Atom atom } },
                Expr.Tuple result]
                }
                || !DistinctBindings(
                    input,
                    scalar,
                    pair,
                    kind
                )
                || !MatchesVariables(tuple.Items, input, scalar) || !MatchesVariables(result.Items, kind, pair))
            {
                return false;
            }

            tag = atom;

            return true;
        }

        private bool TryEmitProjectedMaskResults(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses.Count < 2)
            {
                return false;
            }

            var arms = new List<(ProjectedMask Plan, Integer Mask, Atom Tag, Expr Check)>();
            foreach (var clause in function.Clauses)
            {
                if (clause.Patterns is not [Pattern.Variable input, Pattern.Variable argument]
                    || clause.Guard is not Expr.Binary { Operator: ErlangOperators.AndAlso } guard
                    || ReadProjectedMask(guard.Left, input.Name) is not { } tuple
                    || ReadZeroMask(guard.Right) is not { Input: Expr.Variable number } mask
                    || number.Name != argument.Name || !ReadMaskedPairResult(clause, out var tag))
                {
                    return false;
                }

                arms.Add((tuple, mask.Mask, tag, guard.Right));
            }

            // A private helper can omit both type checks only when every
            // actual call is dominated by these proofs. A fun reference,
            // export, or an unguarded call invalidates the shortcut.
            bool proven = !owner.IsDeclaredNative((function.Name, function.Arity))
                && HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, call) =>
                {
                    if (call.Arguments is not [Expr.Variable input, var value])
                    {
                        return false;
                    }

                    var name = (value as Expr.Variable)?.Name;

                    return caller.Clauses.Any(clause =>
                        clause.Body is Expr.Sequence { Items: [Expr.Match { Value: var producer }, ..] }
                        && ReferenceEquals(producer, call) && clause.Guard is { } guard
                        && ReadMaskUnion(guard, input.Name, name) is { } union
                        && (value is Expr.Literal { Value: Integer } || name is not null && union.Scalar is not null));
                }
                );

            int failure = owner.nextLabel - 2;
            if (!proven)
            {
                owner.Op(IsTuple, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
            }

            for (int i = 0; i < arms.Count; i++)
            {
                var arm = arms[i];
                int next = i + 1 == arms.Count ? failure : Label();
                EmitProjectedMask(
                    arm.Plan,
                    0,
                    2,
                    next,
                    next
                );
                if (proven && arm.Check is Expr.Binary { SourceLine: > 0 } comparison)
                {
                    var line = new BeamSourceLocation(comparison.PreprocessorFile ?? location.File, comparison.SourceLine);
                    if (owner.lastEmittedLine != line)
                    {
                        owner.EmitLine(line);
                    }
                }

                EmitScalarMask(
                    1,
                    2,
                    arm.Mask,
                    next,
                    proven
                );
                EmitOwnedRecordHeap(6, 2);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(arm.Tag);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
                if (next != failure)
                {
                    Mark(next);
                }
            }

            return true;
        }

        private bool TryEmitProjectedMaskCall(FunctionDefinition function)
        {
            if (function.Arity < 3 || function.Arity + 1 >= FirstReservedXRegister || function.Clauses is not [
                { Body: Expr.Call { Module: null } direct } first,
                {
                    Guard: { } guard, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable left, Pattern.Variable right] },
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable tuple, var scalar] } produce
                        },
                        Expr.Call { Module: null, DynamicRemote: false } tail
                    ]
                    }
                } second]
                || !HasUnconditionalParameters(first) || !HasUnconditionalParameters(second)
                || ReadEntryTypeGuard(first, first.Guard) is not { Opcode: IsAtom } test
                || ReadMaskUnion(guard, tuple.Name, (scalar as Expr.Variable)?.Name) is not { } choice
                || !localFunctions.TryGetValue((produce.Function, 2), out var callee)
                || owner.IsDeclaredNative((produce.Function, 2)) || callee.Clauses.Count == 0
                || !callee.Clauses.All(row => ReadMaskedPairResult(row, out _)))
            {
                return false;
            }

            var parameters = second.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. parameters, left, right])
                || parameters[test.Register].Name != tuple.Name || test.Register == 0
                || ReadEntryCall(direct, first.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray()) is not { Module: null } straight
                || ReadEntryCall(produce, parameters.Select(p => p.Name).ToArray()) is not { Module: null } convert)
            {
                return false;
            }

            int number = Array.FindIndex(parameters, p => p.Name == (scalar as Expr.Variable)?.Name);
            if (choice.Scalar is null ? scalar is not Expr.Literal { Value: Integer } : number < 0 || number == test.Register)
            {
                return false;
            }

            var saved = Enumerable.Range(0, function.Arity).Reverse().Where(i => i != number && i != test.Register).ToArray();
            if (ReadEntryCall(tail, [VariableScopeNames.Wildcard, left.Name, right.Name],
                    saved.Select(i => parameters[i].Name).ToArray()) is not { Module: null, SavedInputs: { } loads } finish
                || finish.ConstructedArgument is not null || finish.FunctionArgument is not null || finish.RegisterConstructions is not null
                || loads.Count != saved.Length || loads.Select(x => x.Source).Distinct().Count() != saved.Length
                || tail.Arguments is not [_, Expr.Variable a, Expr.Variable b, ..] || a.Name != left.Name || b.Name != right.Name)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int check = Label();
            int alternative = Label();
            int join = Label();
            owner.Op(IsAtom, LabelTag, check);
            owner.Operand(XRegisterTag, test.Register);
            EmitRegisterTailCall(straight);
            Mark(check);
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, test.Register);
            EmitProjectedMask(
                choice.First,
                test.Register,
                function.Arity,
                alternative,
                failure,
                join
            );
            EmitProjectedMask(
                choice.Second,
                test.Register,
                function.Arity,
                failure,
                failure,
                entry: alternative
            );
            Mark(join);
            if (choice.Scalar is { } mask)
            {
                EmitScalarMask(
                    number,
                    function.Arity,
                    mask,
                    failure,
                    proven: false
                );
            }

            EmitFrameAllocation(function.Arity, saved.Length);
            for (int i = 0; i < saved.Length; i++)
            {
                SaveOutgoingX(saved[i], i);
            }

            EmitEntryCallArguments(convert);
            EmitBranchCall(produce, owner.lastEmittedLine);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitOrderedTailMoves(finish.Moves, finish.Constants, loads);
            int arity = tail.Arguments.Count;
            EmitTailLocal(owner.LocalCallTarget(tail.Function, arity, entries[(tail.Function, arity)]), arity, saved.Length);

            return true;
        }


        private bool TryEmitEntryTupleMaskTail(FunctionDefinition function)
        {
            if (recursiveClosure is null && !owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                && function.Clauses.Count > 1 && (TryEmitProjectedMaskResults(function) || TryEmitProjectedMaskCall(function)))
            {
                return true;
            }

            if (function.Clauses is not [{ Body: Expr.Call { Module: not (null or ErlangModuleNames.Module) } call } clause]
                || ReadEntryTupleMaskGuard(function, clause) is not { } plan
                || call.Arguments.Count != plan.Parameters.Length
                || ReadEntryCall(call, plan.Parameters.Select(parameter => parameter.Name).ToArray()) is not
                { Module: { } module, Moves.Count: 0, Constants.Count: 0 })
            {
                return false;
            }

            var previous = EmitEntryTupleMaskGuard(plan, owner.nextLabel - 2);
            owner.EmitCallLine(call, previous);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(module, call.Function, call.Arguments.Count));

            return true;
        }

        private bool TryEmitEntryTupleMaskCaseGuard(
            FunctionDefinition function,
            Clause clause,
            int failure,
            out Clause checkedClause
        )
        {
            checkedClause = clause;
            if (clause.Body is not Expr.Case
                {
                    Value: Expr.Call { Module: not (null or ErlangModuleNames.Module), DynamicRemote: false }
                }
                || ReadEntryTupleMaskGuard(function, clause) is not { } plan
                || ReadUsedEntryParameters(new Clause([.. plan.Parameters, .. plan.Fields], null, clause.Body)) is not { } used
                || plan.Fields.Any(field => used.Contains(field.Name)))
            {
                return false;
            }

            // Only the whole caller arguments reach the body. The checked
            // field values and accumulators are temporary X operands.
            EmitEntryTupleMaskGuard(plan, failure);
            checkedClause = clause with { Patterns = plan.Parameters, Guard = null };

            return true;
        }

        private EntryTupleMaskGuard? ReadEntryTupleMaskGuard(FunctionDefinition function, Clause clause)
        {
            if (recursiveClosure is not null || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Arity + 1 >= FirstReservedXRegister || function.Clauses.Count != 1
                || clause.Guard is not Expr.Binary { Operator: ErlangOperators.AndAlso } guard
                || ReadZeroMask(guard.Left) is not { } tupleMask
                || ReadZeroMask(guard.Right) is not { Input: Expr.Variable scalar } scalarMask)
            {
                return null;
            }

            var parameters = new Pattern.Variable[function.Arity];
            Pattern.Variable[]? fields = null;
            int tuple = -1;
            for (int index = 0; index < parameters.Length; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable variable)
                {
                    parameters[index] = variable;
                    continue;
                }

                if (tuple >= 0 || clause.Patterns[index] is not AliasPattern alias
                    || !TryReadPatternAlias(alias, out Pattern.Variable binding, out Pattern shape)
                    || shape is not Pattern.Tuple { Items.Count: >= 2 and < CoreAliasDepthLimit } members
                    || members.Items.Any(item => item is not global::Erlang.Pattern.Variable))
                {
                    return null;
                }

                parameters[index] = binding;
                fields = members.Items.Cast<Pattern.Variable>().ToArray();
                tuple = index;
            }

            int scalarRegister = Array.FindIndex(parameters, parameter => parameter.Name == scalar.Name);
            if (fields is null || scalarRegister < 0 || scalarRegister == tuple
                || !DistinctBindings([.. parameters, .. fields])
                || !IsOrderedFold(tupleMask.Input, fields, fields.Length - 1))
            {
                return null;
            }

            return new(
                parameters,
                fields,
                tuple,
                scalarRegister,
                tupleMask.Mask,
                scalarMask.Mask,
                guard.Left
            );
        }

        private BeamSourceLocation EmitEntryTupleMaskGuard(EntryTupleMaskGuard plan, int failure, bool arityChecked = false)
        {
            var mask = new ProjectedMask(plan.Fields.Length, plan.TupleMask, plan.FirstTest);
            var previous = EmitMaskFold(
                plan.Parameters.Length,
                plan.Tuple,
                failure,
                mask,
                arityChecked
            );
            if (plan.Scalar >= 0)
            {
                EmitScalarMask(
                    plan.Scalar,
                    plan.Parameters.Length,
                    plan.ScalarMask,
                    failure,
                    proven: false
                );
            }

            return previous;
        }

        private void EmitProjectedMask(
            ProjectedMask plan,
            int tuple,
            int live,
            int arityFailure,
            int failure,
            int? success = null,
            int? entry = null
        )
        {
            if (entry is int label)
            {
                Mark(label);
            }

            owner.Op(TestArity, LabelTag, arityFailure);
            owner.Operand(XRegisterTag, tuple);
            owner.Operand(BeamWire.UnsignedTag, plan.Width);
            EmitMaskFold(
                live,
                tuple,
                failure,
                plan,
                true,
                success
            );
        }

        private BeamSourceLocation EmitMaskFold(
            int accumulator,
            int tuple,
            int failure,
            ProjectedMask maskPlan,
            bool arityChecked,
            int? success = null
        )
        {
            int field = accumulator + 1;
            if (!arityChecked)
            {
                owner.EmitTupleCheck(tuple, maskPlan.Width, failure);
            }
            owner.EmitTuplePart(tuple, 0, accumulator);
            int union = owner.Import(ErlangModuleNames.Module, ErlangOperators.BitwiseOr, 2);
            for (int index = 1; index < maskPlan.Width; index++)
            {
                owner.EmitTuplePart(tuple, index, field);
                EmitFoldGuardBif(failure, field + 1, union);
                if (index == 1)
                {
                    owner.Operand(XRegisterTag, accumulator);
                }
                else
                {
                    owner.EmitTypedRegister(accumulator, IntegerTypeBits);
                }

                owner.Operand(XRegisterTag, field);
                owner.Operand(XRegisterTag, accumulator);
            }

            var previous = location;
            if (maskPlan.Test is Expr.Binary { SourceLine: > 0 } maskCheck)
            {
                var maskLocation = new BeamSourceLocation(location.File, maskCheck.SourceLine);
                if (maskLocation != (arityChecked ? owner.lastEmittedLine : previous))
                {
                    owner.EmitLine(maskLocation);
                    previous = maskLocation;
                }
            }

            int mask = owner.Import(ErlangModuleNames.Module, ErlangOperators.BitwiseAnd, 2);
            EmitFoldGuardBif(0, accumulator + 1, mask);
            owner.EmitTypedRegister(accumulator, IntegerTypeBits);
            owner.LiteralOperand(maskPlan.Mask);
            EmitMaskResult(accumulator, failure, success);

            return previous;
        }

        private void EmitScalarMask(
            int number,
            int live,
            Integer mask,
            int failure,
            bool proven
        )
        {
            int import = owner.Import(ErlangModuleNames.Module, ErlangOperators.BitwiseAnd, 2);
            EmitFoldGuardBif(proven ? 0 : failure, live, import);
            if (proven)
            {
                owner.EmitTypedRegister(number, IntegerTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, number);
            }

            owner.LiteralOperand(mask);
            EmitMaskResult(live, failure, null);
        }

        private void EmitFoldGuardBif(int rejected, int live, int import)
        {
            owner.Op(GcBifTwo, LabelTag, rejected);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, import);
        }

        private void EmitMaskResult(int accumulator, int failure, int? success)
        {
            owner.Operand(XRegisterTag, accumulator);
            owner.Op(success.HasValue ? ExactNotEqualTest : ExactEqualTest, LabelTag, success ?? failure);
            owner.EmitTypedRegister(accumulator, IntegerTypeBits);
            owner.Operand(BeamWire.IntegerTag, 0);
        }
    }
}
