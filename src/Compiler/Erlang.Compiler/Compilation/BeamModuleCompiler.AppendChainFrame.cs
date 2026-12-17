using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        private static Term[]? ReadConstantArguments(IEnumerable<Expr> expressions)
        {
            var items = new List<Term>();
            foreach (var expression in expressions)
            {
                if (!TryFoldSourceConstant(expression, out var value))
                {
                    return null;
                }

                items.Add(value);
            }

            return items.ToArray();
        }

        // A ++ (B ++ (C ++ D)): evaluate the dynamic operands in source order.
        // Expand only small proper literal prefixes. Reuse the saved tail's
        // slot for the left result when D itself needs a call.
        private bool TryEmitSavedAppendTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [..,
                    Expr.Match
                        {
                            Pattern: Pattern.Variable bound, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: var start,
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: Expr.Call { Arguments: [Expr.List { Items: [Expr.Call { Arguments: [var arg] } seed, ..], Tail: null } parts] } combine,
                                    Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var separator, Right: var end }
                                } append
                            }
                        },
                    Expr.Call { Arguments: [Expr.Tuple { Items: [var type, Expr.Variable result] }, var options] } finish]
                    } body
                } row]
                || !TryResolveOrdinaryCallTarget(seed, out _) || !TryResolveOrdinaryCallTarget(combine, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) && (finish.Function != AutoImportNames.OpenPort || !owner.ResolvesErlangBif(finish))
                || bound.Name != result.Name || IsWildcard(bound)
                || AppendPrefix(start) is not { Count: > 0 } before || AppendPrefix(separator) is not { Count: > 0 } after
                || ReadConstantArguments(before) is not { } prefix || ReadConstantArguments(after) is not { } suffix
                || ReadConstantArguments(parts.Items.Skip(1)) is not { } rest || !TryFoldSourceConstant(arg, out var input)
                || !TryFoldSourceConstant(type, out var tag) || !TryFoldSourceConstant(options, out var settings))
            {
                return false;
            }

            var at = location;
            Expr.Call? convert = null;
            if (row.Patterns is [Pattern.Variable source] && body.Items.Count == 2
                && end is Expr.Call { Arguments: [Expr.Variable variable] } transform && variable.Name == source.Name
                && DistinctBindings(source, bound) && TryResolveOrdinaryCallTarget(transform, out _))
            {
                convert = transform;
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
            }
            else if (row.Patterns.Count == 0 && body.Items is [Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Call prepare }, _, _]
                && end is Expr.Variable use && use.Name == saved.Name && DistinctBindings(saved, bound)
                && TryResolveOrdinaryCallTarget(prepare, out _) && ReadConstantArguments(prepare.Arguments) is { } constants)
            {
                EmitFrameAllocation(0, 1);
                EmitFrameInitialization(0, 1);
                for (int i = constants.Length - 1; i >= 0; --i)
                {
                    owner.EmitConstant(constants[i], i);
                }

                at = EmitBranchCall(prepare, at);
                SaveOutgoingX(0, 0);
            }
            else
            {
                return false;
            }

            owner.EmitConstant(input, 0);
            at = EmitBranchCall(seed, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Cons.From(rest));
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(combine, at);
            if (convert is not null)
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(convert, at);
            }

            EmitOwnedRecordHeap(ConsHeapWords * suffix.Length, 1);
            for (int i = suffix.Length - 1; i >= 0; --i)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(suffix[i]);
                owner.Operand(convert is null && i == suffix.Length - 1 ? YRegisterTag : XRegisterTag,
                    convert is null && i < suffix.Length - 1 ? 1 : 0);
                owner.Operand(XRegisterTag, convert is null || i == 0 ? 1 : 0);
            }

            if (convert is not null)
            {
                owner.MoveToX0(YRegisterTag, 0);
            }

            EmitRangeTrim(1, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitOwnedRecordHeap(ConsHeapWords * prefix.Length + 3, 1);
            for (int i = prefix.Length - 1; i >= 0; --i)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix[i]), 0, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(settings, 1);
            EmitBranchTail(finish, 0, at);

            return true;
        }

        private sealed record RangeWindow(
            Expr.Call Collect,
            Expr.Binary Offset,
            Expr.Binary Limit,
            Expr.Call Count,
            Expr.Binary Threshold,
            Expr.Call Prefix,
            Expr.Binary PrefixCount,
            Expr.Call Reverse,
            Expr.Call Slice,
            Expr.Binary SuffixCount,
            Expr.Call Restore,
            Expr.Binary Append,
            Term Separator,
            Expr.Call Transform,
            Expr.Call Map,
            Term Tail,
            long Minimum,
            long Maximum
        );

        private RangeWindow? ReadRangeWindow(FunctionDefinition function)
        {
            if (function.Arity != 7 || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable data, Pattern.Variable state, Pattern.Variable start, Pattern.Variable from,
                    Pattern.Variable end, Pattern.Variable to, Pattern.Variable amount],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable input, Expr.Variable context,
                    Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable x, Right: Expr.Variable delta } offset,
                    Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable y, Right: Expr.Variable increment } limit]
                        } collect,
                        Clauses: [{ Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Nil } },
                        {
                            Guard: null, Patterns: [Pattern.Variable list], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Pattern.Variable shortened, Value: Expr.Case
                                    {
                                        Value: Expr.Binary
                                        {
                                            Operator: ErlangOperators.LessOrEqual, Left: Expr.Call
                                            {
                                                Function: AutoImportNames.Length,
                                                Arguments: [Expr.Variable measured]
                                            } length, Right: Expr.Binary threshold
                                        }
                                    } check
                                },
                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call { Module: null, DynamicRemote: false } transform },
                            Expr.List { Tail: null, Items: [Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rows] } map, Expr.Literal tail] }]
                            }
                        }]
                    }
                }]
                || !IsEmptyListPattern(nil) || !ReadBooleanBranches(check, out var yes, out var no)
                || yes is not Expr.Variable keep || no is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable before, Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Sublist,
                            Arguments: [Expr.Variable original, Expr.Binary prefixCount]
                        } prefix
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable after, Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                            Arguments: [Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.Sublist, Arguments: [
                            Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, Arguments: [Expr.Variable source] } reverse,
                            Expr.Binary suffixCount]
                            } slice]
                        } restore
                    },
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable left,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.List { Items: [var middle], Tail: null },
                            Right: Expr.Variable right
                        }
                    } append]
                }
                || !DistinctBindings(
                    data,
                    state,
                    start,
                    from,
                    end,
                    to,
                    amount,
                    list,
                    shortened,
                    result,
                    before,
                    after
                )
                || data.Name != input.Name || context.Name != state.Name || x.Name != start.Name || y.Name != end.Name
                || amount.Name != delta.Name || amount.Name != increment.Name || !owner.ResolvesErlangBif(length)
                || !IsBound(threshold, amount) || !IsBound(prefixCount, amount) || !IsBound(suffixCount, amount)
                || measured.Name != list.Name || original.Name != list.Name || source.Name != list.Name || keep.Name != list.Name
                || left.Name != before.Name || right.Name != after.Name || !TryFoldSourceConstant(middle, out var separator)
                || !MatchesVariables(
                    transform.Arguments,
                    shortened,
                    start,
                    from,
                    end,
                    to
                ) || rows.Name != result.Name
                || !entries.ContainsKey((transform.Function, 5)) || !entries.ContainsKey((map.Function, 1))
                || !localFunctions.TryGetValue((collect.Function, 4), out var producer) || owner.IsDeclaredNative((producer.Name, 4))
                || ReadRangeCollection(producer) is null)
            {
                return null;
            }

            long minimum = long.MaxValue;
            long maximum = long.MinValue;
            if (!HasOnlyLocalCalls(
                function,
                7,
                (caller, call) =>
            {
                if (caller.Arity != 3 || ReadIntervalPlan(caller) is not { } plan || !ReferenceEquals(plan.Continue, call))
                {
                    return false;
                }

                minimum = Math.Min(minimum, Math.Min((long)plan.Same.Value, (long)plan.Different.Value));
                maximum = Math.Max(maximum, Math.Max((long)plan.Same.Value, (long)plan.Different.Value));

                return true;
            }
            ))
            {
                return null;
            }

            return new(
                collect,
                offset,
                limit,
                length,
                threshold,
                prefix,
                prefixCount,
                reverse,
                slice,
                suffixCount,
                restore,
                append,
                separator,
                transform,
                map,
                tail.Value,
                minimum,
                maximum
            );

            static bool IsBound(Expr.Binary operation, Pattern.Variable amount) =>
                operation is { Operator: ErlangOperators.Plus, Left: Expr.Literal { Value: Integer value }, Right: Expr.Variable variable }
                && variable.Name == amount.Name && value.Value >= int.MinValue && value.Value <= int.MaxValue;
        }

        private bool TryEmitRangeWindow(FunctionDefinition function)
        {
            if (ReadRangeWindow(function) is not { } plan)
            {
                return false;
            }

            int present = Label();
            int shorten = Label();
            int join = Label();
            var at = location;
            owner.EmitArithmeticLine(plan.Offset.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Offset.Operator, 7);
            owner.EmitTypedRegister(2, NumberTypeBits);
            Delta(6, XRegisterTag);
            owner.Operand(XRegisterTag, 7);
            owner.EmitArithmeticLine(plan.Limit.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Limit.Operator, 8);
            owner.Operand(XRegisterTag, 4);
            Delta(6, XRegisterTag);
            owner.Operand(XRegisterTag, 8);
            EmitFrameAllocation(9, 6);
            EmitFrameInitialization(0, 1);
            for (int slot = 1; slot <= 5; slot++)
            {
                SaveOutgoingX(7 - slot, slot);
            }

            owner.MoveRegister(
                XRegisterTag,
                8,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                7,
                XRegisterTag,
                2
            );
            at = EmitBranchCall(plan.Collect, at);
            SaveOutgoingX(0, 0);
            owner.Op(IsNil, LabelTag, present);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.EmitFrameReturn(6);
            Mark(present);
            owner.EmitCallLine(plan.Count, at);
            at = CallLocation(plan.Count, at);
            EmitUnaryGc(plan.Count.Function, 1);
            owner.EmitTypedRegister(0, ConsTypeBits);
            owner.Operand(XRegisterTag, 0);
            Add(plan.Threshold, 1);
            long threshold = (long)((Integer)((Expr.Literal)plan.Threshold.Left).Value).Value;
            owner.Op(IsGreaterOrEqual, LabelTag, shorten);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                plan.Minimum + threshold,
                plan.Maximum + threshold
            );
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                1,
                ListLengthTypeMaximum
            );
            ReloadOutgoingY(0, 0);
            JumpTo(join);
            Mark(shorten);
            Add(plan.PrefixCount, 0);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(plan.Prefix, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(plan.Reverse, at);
            Add(plan.SuffixCount, 1);
            EmitFrameInitialization(1, 2);
            at = EmitBranchCall(plan.Slice, at);
            at = EmitBranchCall(plan.Restore, at);
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.LiteralOperand(plan.Separator), 0, 1);
            ReloadOutgoingY(0, 0);
            EmitFrameInitialization(0, 1);
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            EmitAppend();
            Mark(join);
            for (int slot = 2; slot <= 5; slot++)
            {
                ReloadOutgoingY(slot, 6 - slot);
            }

            EmitRangeTrim(6, 0);
            at = EmitBranchCall(plan.Transform, at);
            at = EmitBranchCall(plan.Map, at);
            EmitOwnedRecordHeap(2, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Term.List(plan.Tail));
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            return true;

            void Delta(int index, int tag) =>
                owner.EmitTypedRegister(
                    index,
                    IntegerTypeBits,
                    plan.Minimum,
                    plan.Maximum,
                    tag
                );

            void Add(Expr.Binary operation, int live)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitCheckedArithmetic(operation.Operator, live);
                Delta(1, YRegisterTag);
                owner.LiteralOperand(((Expr.Literal)operation.Left).Value);
                owner.Operand(XRegisterTag, 1);
            }
        }

        private bool TryEmitProjectedAppendChain(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b, Pattern.Variable c],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y] } first,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Call
                            {
                                Arguments: [
                        Expr.Variable key, Expr.RecordAccess { Value: Expr.Variable source } access]
                            } second,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Call
                                {
                                    Arguments: [
                            Expr.Variable p, Expr.Variable q, Expr.Variable r]
                                } third,
                                Right: Expr.Call { Arguments: [Expr.Variable u, Expr.Variable v] } fourth
                            } inner
                        } middle
                    } outer
                }]
                || !DistinctBindings(a, b, c) || x.Name != a.Name || y.Name != b.Name || key.Name != a.Name || source.Name != b.Name
                || p.Name != a.Name || q.Name != b.Name || r.Name != c.Name || u.Name != a.Name || v.Name != b.Name
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryResolveOrdinaryCallTarget(third, out _) || !TryResolveOrdinaryCallTarget(fourth, out _))
            {
                return false;
            }

            int bad = Label();
            EmitBranchFrame(3, 1);
            var at = EmitBranchCall(first, location);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                2,
                Term.A(access.Name),
                access.Arity
            );
            owner.EmitTuplePart(
                2,
                access.Index,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(second, at);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 3);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(third, at);
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            TrimConsumedInput(3);
            at = EmitBranchCall(fourth, at);
            Reduce(inner, 2, false);
            Reduce(middle, 0, false);
            Reduce(outer, 0, true);
            Mark(bad);
            owner.Op(BadRecord, YRegisterTag, 2);

            return true;

            void Reduce(Expr.Binary append, int slot, bool tail)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(slot, 0);
                if (!tail)
                {
                    if (slot == 0)
                    {
                        TrimConsumedInput(2);
                    }
                    else
                    {
                        EmitFrameInitialization(slot, slot + 1);
                    }
                }

                owner.EmitArithmeticLine(append.SourceLine, ref at);
                if (tail)
                {
                    EmitAppendTail(2);
                }
                else
                {
                    EmitAppend();
                }
            }
        }

        private bool TryEmitRetainedArgumentCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Variable first, Erlang.Pattern.Variable middle, Erlang.Pattern.Variable last], Body: var body
                    }]
                || !DistinctBindings(first, middle, last))
            {
                return false;
            }

            // A second call consuming the same arguments can release the
            // entire input frame. Preserve the first result in the highest
            // slot as soon as the corresponding input has been reloaded.
            if (body is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Call left,
                    Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Call right }
                }
                && MatchesVariables(
                    left.Arguments,
                    first,
                    middle,
                    last
                ) && MatchesVariables(
                    right.Arguments,
                    first,
                    middle,
                    last
                )
                && TryResolveOrdinaryCallTarget(left, out _) && TryResolveOrdinaryCallTarget(right, out _)
                && ReadRetainedAppendPrefix(separator) is { Length: > 0 } prefix)
            {
                SaveAll();
                var at = EmitBranchCall(left, location);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 3);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(0, 2);
                EmitRangeTrim(2, 1);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(right, at);
                EmitAppendPrefixInX1(prefix);
                ReloadOutgoingY(0, 0);
                EmitAppendTail(1);

                return true;
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var source }, Expr.Call tail]
                }
                || !DistinctBindings(
                    first,
                    middle,
                    last,
                    result
                )
                || !MatchesVariables(
                    tail.Arguments,
                    first,
                    result,
                    middle,
                    last
                )
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            var calls = new Stack<Expr.Call>();
            while (source is Expr.Call { Arguments: [var argument] } call && TryResolveOrdinaryCallTarget(call, out _))
            {
                calls.Push(call);
                source = argument;
            }

            if (source is not Expr.RecordAccess { Value: Expr.Variable variable } access || variable.Name != middle.Name
                || calls.Count == 0 || access.Index < 1 || access.Index >= access.Arity)
            {
                return false;
            }

            // The local record failure precedes the first effect. All three
            // inputs survive every call, so only the inserted value lives in X0.
            int bad = Label();
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                1,
                Term.A(access.Name),
                access.Arity
            );
            SaveAll();
            owner.EmitTuplePart(1, access.Index, 0);
            var previous = location;
            foreach (var stage in calls)
            {
                previous = EmitBranchCall(stage, previous);
            }

            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 0);
            if (target is not null)
            {
                owner.EmitCallLine(tail, previous);
            }
            EmitTerminalCallTail(
                tail,
                target,
                true,
                3
            );
            Mark(bad);
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;

            void SaveAll()
            {
                EmitFrameAllocation(function.Arity, function.Arity);
                for (int i = function.Arity - 1; i >= 0; i--)
                {
                    SaveOutgoingX(i, function.Arity - i - 1);
                }
            }
        }

        private void EmitAppendTail(int size)
        {
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
            owner.Operand(BeamWire.UnsignedTag, size);
        }

        private bool TryEmitCapturedAndForwarded(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    {
                        Arguments: [
                Expr.Fun { SelfName: null } closure, Expr.Variable forwarded]
                    } call
                } clause]
                || !HasUnconditionalParameters(clause) || function.Arity < 2
                || clause.Patterns[^1] is not Pattern.Variable last || forwarded.Name != last.Name
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters))
            {
                return false;
            }

            var bindings = parameters.ToDictionary(p => p.Name, _ => (Term)Nil.Value);
            var captures = ClosureCaptures.Capture(closure, bindings);
            if (captures.Count == 0 || captures.Count + closure.Clauses[0].Patterns.Count > BeamWire.MaximumArity)
            {
                return false;
            }

            var registers = parameters.Select((p, index) => (p.Name, index)).ToDictionary(pair => pair.Name, pair => pair.index);
            owner.EmitClosureAllocation(captures.Count, function.Arity, 1);
            EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
            if (function.Arity > 2)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    function.Arity - 1,
                    XRegisterTag,
                    1
                );
            }

            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitNonemptyReduction(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: var empty },
                { Guard: null, Patterns: [Pattern.List { Tail: null, Items: [Pattern.Variable value] }], Body: Expr.Variable only },
                {
                    Guard: null, Patterns: [Pattern.List { Tail: Pattern.Variable rest, Items: [Pattern.Variable head] }],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable input, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: var prefix,
                            Right: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recurse
                        }
                    } append
                }]
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(empty, out _) || !DistinctBindings(value)
                || !DistinctBindings(head, rest) || only.Name != value.Name || input.Name != head.Name || next.Name != rest.Name
                || recurse.Function != function.Name || AppendPrefix(prefix) is not { Count: > 0 } elements
                || !elements.All(e => e is Expr.Literal) || owner.IsDeclaredNative((function.Name, 1))
                || !HasOnlyLocalCalls(function, 1, (caller, call) => ReferenceEquals(call, recurse)
                    || caller.Clauses.Any(row => IsNonemptyListInvocation(row, call))))
            {
                return false;
            }

            int many = Label();
            owner.EmitNonemptyList(0, failure);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsNil, LabelTag, many);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(many);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(recurse, location);
            EmitOwnedRecordHeap(elements.Count * 2, 1);
            for (int i = elements.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(((Expr.Literal)elements[i]).Value), 0, i == 0 ? 1 : 0);
            }

            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppendTail(1);

            return true;
        }

        private static bool IsNonemptyListInvocation(Clause row, Expr.Call call)
        {
            if (call.Arguments is not [Expr.Variable variable]
                || row.Body is not Expr.Try { Body: Expr.Call outer }
                || !outer.Arguments.Any(arg => ReferenceEquals(arg, call)))
            {
                return false;
            }

            return row.Patterns.OfType<Pattern.List>().SelectMany(list => list.Items).OfType<Pattern.Tuple>()
                .SelectMany(tuple => tuple.Items).OfType<AliasPattern>().Any(alias =>
                    TryReadPatternAlias(alias, out var name, out var shape) && name.Name == variable.Name
                    && shape is Pattern.List { Items.Count: > 0 });
        }

        private sealed record TupleAppendStep(
            int Group,
            int Field,
            Expr.Call Format,
            Term[] Constants,
            Expr.Binary Join,
            Term? Separator
        );

        private bool TryEmitTupleAppendFrames(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Patterns: [Pattern.Variable input], Guard: var guard, Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match
                            {
                                Pattern: Pattern.Variable rest, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Remainder,
                                    Left: Expr.Variable original, Right: Expr.Literal { Value: Integer modulus }
                                } rem
                            },
                    Expr.Match
                            {
                                Pattern: Pattern.Variable quotient, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.IntegerDivide,
                                    Left: Expr.Variable same, Right: Expr.Literal { Value: Integer divisor }
                                } div
                            },
                    Expr.Match
                            {
                                Pattern: Pattern.Tuple pattern, Value: Expr.Call
                                {
                                    Arguments: [
                        Expr.Call { Arguments: [Expr.Variable argument] } load]
                                } convert
                            } match,
                    Expr.Call { Module: { } module, DynamicRemote: false, Arguments: [var prefix, var chain] } consume]
                        }
                    }]
                || !IsUnaryEntryTest(guard, AutoImportNames.IsInteger, input) || original.Name != input.Name || same.Name != input.Name
                || quotient.Name != argument.Name || !TryFoldSourceConstant(prefix, out var receiver)
                || !Static(load) || !Static(convert) || pattern.Items.Count < 1)
            {
                return false;
            }

            var columns = new List<(Pattern.Variable Value, int Group, int Field)>();
            for (int i = 0; i < pattern.Items.Count; i++)
            {
                if (pattern.Items[i] is not Pattern.Tuple group || group.Items.Count < 2)
                {
                    return false;
                }

                for (int j = 0; j < group.Items.Count; j++)
                {
                    if (group.Items[j] is not Pattern.Variable field)
                    {
                        return false;
                    }

                    columns.Add((field, i, j));
                }
            }

            int size = columns.Count;
            columns.Add((rest, -1, 0));
            if (!DistinctBindings([input, quotient, .. columns.Select(c => c.Value)]) || size >= FirstReservedXRegister)
            {
                return false;
            }

            var plan = new List<TupleAppendStep>();
            Term? suffix = null;
            foreach (var column in columns)
            {
                if (chain is not Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Call
                        {
                            Arguments: [Expr.Variable name, ..]
                        } format
                    } join
                    || name.Name != column.Value.Name || !Static(format)
                    || ReadConstantArguments(format.Arguments.Skip(1)) is not { } constants
                    || constants.Length >= FirstReservedXRegister - 1)
                {
                    return false;
                }

                Term? separator = null;
                if (column.Group < 0)
                {
                    if (!TryFoldSourceConstant(join.Right, out suffix))
                    {
                        return false;
                    }
                }
                else
                {
                    if (join.Right is not Expr.Binary { Operator: ErlangOperators.Append, Left: var literal, Right: var tail }
                        || AppendPrefix(literal) is not [var single] || !TryFoldSourceConstant(single, out separator))
                    {
                        return false;
                    }

                    chain = tail;
                }

                plan.Add(new(
                    column.Group,
                    column.Field,
                    format,
                    constants,
                    join,
                    separator
                ));
            }

            int failure = owner.nextLabel - 2;
            int invalid = Label();
            EmitProjectionTest(IsInteger, 0, failure);
            var at = location;
            Arithmetic(
                rem,
                modulus,
                1,
                1
            );
            Arithmetic(
                div,
                divisor,
                2,
                0
            );
            EmitFrameAllocation(2, size);
            EmitFrameInitialization(0, size - 1);
            SaveOutgoingX(1, size - 1);
            at = EmitBranchCall(load, at);
            at = EmitBranchCall(convert, at);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                pattern.Items.Count,
                invalid
            );
            for (int i = 0; i < pattern.Items.Count; i++)
            {
                int slot = size - 2 - i;
                owner.EmitTuplePart(
                    0,
                    i,
                    slot,
                    outputTag: YRegisterTag
                );
                EmitTupleShapeTest(
                    YRegisterTag,
                    slot,
                    ((Pattern.Tuple)pattern.Items[i]).Items.Count,
                    invalid
                );
            }

            var saved = EmitAppendProjections(
                plan,
                size,
                pattern,
                ref at
            );
            owner.EmitConstant(suffix!, 1);
            Append(plan[^1].Join);
            int removed = 0;
            for (int i = size - 1; i >= 0; i--)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.LiteralOperand(plan[i].Separator!), 0, 1);
                int slot = saved[i] - removed;
                ReloadOutgoingY(slot, 0);
                if (i == 0 || slot == 0)
                {
                    int count = i == 0 ? size - removed : 1;
                    removed += count;
                    EmitRangeTrim(count, size - removed);
                }
                else
                {
                    owner.InitStackSlot(slot);
                }

                Append(plan[i].Join);
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(receiver, 0);
            owner.EmitCallLine(consume, at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(module, consume.Function, 2));
            owner.Operand(BeamWire.UnsignedTag, 0);
            Mark(invalid);
            owner.EmitLine(match.SourceLine == 0 ? location : new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            bool Static(Expr.Call call) => !call.DynamicRemote && (call.Module is not null || TryResolveOrdinaryCallTarget(call, out _));

            void Arithmetic(
                Expr.Binary expression,
                Integer value,
                int live,
                int destination
            )
            {
                owner.EmitArithmeticLine(expression.SourceLine, ref at);
                EmitCheckedArithmetic(expression.Operator, live);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.LiteralOperand(value);
                owner.Operand(XRegisterTag, destination);
            }

            void Append(Expr.Binary join)
            {
                owner.EmitArithmeticLine(join.SourceLine, ref at);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            }
        }

        // The remainder survives all projections. Outer tuple fields stay
        // on the stack until their last use, then that slot can hold the
        // previous call result. Assign the lowest available logical slot
        // before reversing the stack indices as in pre-codegen.
        private int[] EmitAppendProjections(
            List<TupleAppendStep> plan,
            int size,
            Pattern.Tuple pattern,
            ref BeamSourceLocation at
        )
        {
            var saved = new int[size];
            var free = new SortedSet<int>(Enumerable.Range(pattern.Items.Count + 1, size - pattern.Items.Count - 1));
            for (int i = 0; i < plan.Count; i++)
            {
                var part = plan[i];
                if (part.Group < 0)
                {
                    saved[i - 1] = size - 1;
                    owner.Op(Swap, YRegisterTag, size - 1);
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    int source = part.Group + 1;
                    EmitSavedTuplePart(
                        size - 1 - source,
                        part.Field,
                        XRegisterTag,
                        i == 0 ? 0 : 1
                    );
                    if (part.Field + 1 == ((Pattern.Tuple)pattern.Items[part.Group]).Items.Count)
                    {
                        free.Add(source);
                    }

                    if (i != 0)
                    {
                        int next = free.Min;
                        free.Remove(next);
                        saved[i - 1] = size - 1 - next;
                        SaveOutgoingX(0, saved[i - 1]);
                        owner.MoveToX0(XRegisterTag, 1);
                    }
                }

                for (int j = part.Constants.Length - 1; j >= 0; j--)
                {
                    owner.EmitConstant(part.Constants[j], j + 1);
                }

                at = EmitBranchCall(part.Format, at);
            }

            return saved;
        }

        private bool TryEmitAppendChainFrame(FunctionDefinition function)
        {
            if (TryEmitTupleAppendFrames(function))
            {
                return true;
            }

            if (function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            Expr body = clause.Body;
            Expr.Call? consumer = null;
            Term? tupleMember = null;
            if (body is Expr.Call { DynamicRemote: false, Arguments: [var argument] } call
                && call.Module is not (null or ErlangModuleNames.Module))
            {
                consumer = call;
                body = argument;
            }
            else if (body is Expr.Tuple { Items: [var value, var constant] }
                && AttributeLiteral.TryNormalizeConstant(constant, out Term member))
            {
                tupleMember = member;
                body = value;
            }

            if (body is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable retained,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var prefix,
                        Right: Expr.Binary { Operator: ErlangOperators.Append } inner
                    }
                } outer
                || AppendPrefix(prefix) is not { Count: > 0 } items
                || !items.All(item => AttributeLiteral.TryNormalizeConstant(item, out _))
                || AppendPrefix(inner.Left) is not null
                || !IsPreparedOperand(inner.Left) || !IsPreparedOperand(inner.Right))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(pattern => pattern.Name).ToArray();
            int saved = Array.IndexOf(parameters, retained.Name);
            var append = new Expr.Call(ErlangModuleNames.Module, ErlangOperators.Append, [inner.Left, inner.Right]);
            if (saved < 0 || retained.Name == VariableScopeNames.Wildcard
                || ReadEntryCall(append, parameters) is not { } first)
            {
                return false;
            }

            const int frame = 1;
            EmitFrameAllocation(Math.Max(saved + 1, EntryCallLiveCount(first, parameters)), frame);
            owner.MoveRegister(
                XRegisterTag,
                saved,
                YRegisterTag,
                0
            );
            EmitEntryCallArguments(first);
            var previous = location;
            owner.EmitArithmeticLine(inner.SourceLine, ref previous);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);

            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords * items.Count);
            owner.Operand(BeamWire.UnsignedTag, 1);
            for (int index = items.Count - 1; index >= 0; index--)
            {
                AttributeLiteral.TryNormalizeConstant(items[index], out Term head);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(head);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, index == 0 ? 1 : 0);
            }

            Load(0);
            if (consumer is null && tupleMember is null)
            {
                owner.EmitArithmeticLine(outer.SourceLine, ref previous);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
                owner.Operand(BeamWire.UnsignedTag, frame);

                return true;
            }

            owner.Op(TrimFrame, BeamWire.UnsignedTag, frame);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref previous);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            if (consumer is not null)
            {
                owner.EmitCallLine(consumer, previous);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(consumer.Module!, consumer.Function, 1));
                owner.Operand(BeamWire.UnsignedTag, 0);
            }
            else
            {
                EmitTupleWithX0([(null, null), (null, tupleMember)]);
                owner.EmitFrameReturn(0);
            }

            return true;
        }
    }
}
