using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitInsertedClosure(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || parentFunction is null || function.Arity < 1
                || function.Arity + 1 > BeamWire.MaximumArity || function.Clauses is not [
                { Guard: null, Body: Expr.Call tail } row]
                || !HasUnconditionalParameters(row) || tail.Arguments.Count != function.Arity + 1
                || !TryResolveOrdinaryCallTarget(tail, out var module))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters))
            {
                return false;
            }

            int insert = tail.Arguments.ToList().FindIndex(expr => expr is Expr.Fun);
            if (insert < 0 || insert >= parameters.Length || tail.Arguments[insert] is not Expr.Fun { SelfName: null } closure
                || !MatchesVariables(tail.Arguments.Where((_, i) => i != insert).ToArray(), parameters))
            {
                return false;
            }

            var captures = ClosureCaptures.Capture(closure, parameters.ToDictionary(v => v.Name, _ => (Term)Nil.Value));
            if (captures.Count != 1 || !captures.ContainsKey(parameters[insert].Name))
            {
                return false;
            }

            // Shift the remaining arguments before the sole captured input
            // is replaced. The heap check still sees the original live range.
            owner.EmitClosureAllocation(1, function.Arity, 1);
            for (int i = function.Arity; i > insert; i--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    i - 1,
                    XRegisterTag,
                    i
                );
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [parameters[insert].Name] = insert };
            EmitGeneralClosure(
                closure,
                heapChecked: true,
                destination: insert,
                captureRegisters: registers
            );
            EmitRegisterTailTarget(tail with { Module = module }, tail.Arguments.Count);

            return true;
        }

        private bool TryEmitTerminalCheckedPipeline(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    .., Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: var expression } match, Expr.Call tail]
                    } sequence
                }]
                || ReadEntryCall(tail, [], allowControlTransfer: true) is not { } end)
            {
                return false;
            }

            var actions = new List<EntryCall>();
            foreach (var step in sequence.Items.SkipLast(2))
            {
                var run = step is Expr.Match discard && IsEffectWildcard(discard.Pattern) ? discard.Value : step;
                if (run is not Expr.Call action || ReadEntryCall(action, []) is not { } entry)
                {
                    return false;
                }

                actions.Add(entry);
            }

            var chain = new List<EntryCall>();
            while (expression is Expr.Call { Arguments: [var inner] } projection
                && TryResolveOrdinaryCallTarget(projection, out var target))
            {
                chain.Add(new(
                    projection,
                    target,
                    [],
                    []
                ));
                expression = inner;
            }

            if (chain.Count == 0 || expression is not Expr.Call input || ReadEntryCall(input, []) is not { } initial)
            {
                return false;
            }

            int reject = Label();
            EmitFrameAllocation(0, 0);
            actions.Add(initial);
            actions.AddRange(chain.AsEnumerable().Reverse());
            var at = EmitProjectionChain(actions.ToArray());
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            EmitEntryCallArguments(end);
            EmitPreparedFrameTail(end, at, 0);
            EmitTaggedCallMatchFailure(
                match,
                reject,
                at,
                CallLocation(tail, at),
                forceLine: true
            );

            return true;
        }

        // In a map-fold the list tail, accumulator and invariant parameters
        // cross the callback. The returned pair dies at the recursive call,
        // so neither projection needs a stack slot.
        private bool TryEmitProjectedListFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest },
                        Pattern.Variable state, Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable item, Pattern.Variable updated] },
                            Value: Expr.Call step
                        },
                            Expr.Call
                        {
                            Arguments: [.., Expr.Variable suffix, Expr.Variable next,
                                Expr.List { Items: [Expr.Variable pushed], Tail: Expr.Variable previous }]
                        } repeat
                        ]
                    }
                } row,
                {
                    Guard: null, Patterns: [.., var nil, Pattern.Variable last, Pattern.Variable reversed],
                    Body: Expr.Tuple
                    {
                        Items: [
                            Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                            DynamicRemote: false, Arguments: [Expr.Variable list]
                        } finish,
                            Expr.Variable returned]
                    }
                } end]
                || !IsEmptyListPattern(nil) || !DistinctBindings(last, reversed)
                || list.Name != reversed.Name || returned.Name != last.Name
                || rest.Name != suffix.Name || updated.Name != next.Name || item.Name != pushed.Name
                || previous.Name != acc.Name || !HasOrdinaryClosedTryTarget(repeat)
                || repeat.Function != function.Name || repeat.Arguments.Count != function.Arity
                || !HasOrdinaryClosedTryTarget(step) || !HasFixedTupleCallResult(step, 2))
            {
                return false;
            }

            int cursor = function.Arity - 3;
            if (row.Patterns.Take(cursor).Any(p => p is not Erlang.Pattern.Variable)
                || end.Patterns.Take(cursor).Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([last, reversed, .. end.Patterns.Take(cursor)
                    .OfType<Pattern.Variable>().Where(p => !IsWildcard(p))]))
            {
                return false;
            }

            var prefix = row.Patterns.Take(cursor).Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. prefix, head, rest, acc, state, item, updated])
                || !MatchesVariables(step.Arguments, [.. prefix, head, state])
                || !MatchesVariables(repeat.Arguments.Take(cursor).ToArray(), prefix))
            {
                return false;
            }

            int done = Label();
            int frame = cursor + 2;
            owner.Op(IsNonemptyList, LabelTag, done);
            owner.Operand(XRegisterTag, cursor);
            EmitFrameAllocation(function.Arity, frame);
            SaveOutgoingX(cursor + 2, 1);
            for (int i = cursor - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, frame - 1 - i);
            }

            owner.Op(GetList, XRegisterTag, cursor);
            owner.Operand(XRegisterTag, cursor);
            owner.Operand(YRegisterTag, 0);
            owner.EmitCallLine(step, location);
            Call(null, step.Function, step.Arguments.Count);

            // Reserve the cons while X0 still roots both fields. The
            // second extraction can target its outgoing argument directly.
            EmitOwnedRecordHeap(2, 1);
            owner.EmitTuplePart(0, 0, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                YRegisterTag,
                1,
                cursor + 2
            );
            owner.EmitTuplePart(0, 1, cursor + 1);
            ReloadOutgoingY(0, cursor);
            for (int i = cursor - 1; i >= 0; i--)
            {
                ReloadOutgoingY(frame - 1 - i, i);
            }

            int entry = entries[(function.Name, function.Arity)];
            EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, entry), function.Arity, frame);

            Mark(done);
            owner.EmitNilTest(XRegisterTag, cursor, failure);
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(cursor + 1, 0);
            owner.MoveToX0(XRegisterTag, cursor + 2);
            owner.EmitCallLine(finish, location);
            Call(finish.Module, finish.Function, 1);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitPairStateFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable final], Body: Expr.Variable identity },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable rest] },
                            Value: var expression
                        } match,
                        Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call combine }, Expr.Call recur]
                    }
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(final) || final.Name != identity.Name
                || !DistinctBindings(
                    input,
                    state,
                    item,
                    rest,
                    saved
                ) || ReadProjectionChain(expression, input.Name) is not { } load
                || !MatchesVariables(combine.Arguments, item, state) || !TryResolveOrdinaryCallTarget(combine, out var target)
                || !MatchesVariables(recur.Arguments, rest, saved) || !HasOrdinaryClosedTryTarget(recur)
                || recur.Function != function.Name)
            {
                return false;
            }

            int step = Label();
            int failed = Label();
            owner.EmitNilTest(XRegisterTag, 0, step);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(step);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            var pair = EmitProjectionChain(load);
            owner.EmitTupleCheck(0, 2, failed);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 0);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            var at = EmitBranchCall(combine with { Module = target }, pair);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                recur,
                null,
                [],
                []
            ), at, 1);
            EmitTaggedCallMatchFailure(
                match,
                failed,
                pair,
                at,
                forceLine: true
            );

            return true;
        }

        private bool TryEmitDelimitedCollection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable values],
                    Body: Expr.Tuple { Items: [var finish, Expr.Variable previous] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable accumulator],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable next,
                        Expr.List { Items: [Expr.Variable element], Tail: Expr.Variable prior }]
                    } recur
                },
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable list], Body: Expr.Tuple { Items: [var complete, var end] } }]
                || !TryReadPatternAlias(alias, out var original, out var shape) || !DistinctBindings(original, values)
                || shape is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal marker], Tail: { } suffix }],
                    Tail: { } skipped
                }
                || !IsEffectWildcard(suffix) || !IsEffectWildcard(skipped) || previous.Name != original.Name
                || ReadProjectionChain(finish, values.Name) is not { } stop
                || !DistinctBindings(head, tail, accumulator) || next.Name != tail.Name
                || element.Name != head.Name || prior.Name != accumulator.Name || !HasOrdinaryClosedTryTarget(recur)
                || recur.Function != function.Name || !IsEmptyListPattern(empty) || IsWildcard(list)
                || ReadProjectionChain(complete, list.Name) is not { } done || !TryFoldSourceConstant(end, out var terminal))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int consume = Label();
            int exhausted = Label();
            owner.EmitNonemptyList(0, exhausted);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitNonemptyList(2, consume);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 4);
            owner.Op(ExactEqualTest, LabelTag, consume);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(marker.Value);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitProjectionChain(stop);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(1);

            Mark(consume);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitRegisterTailTarget(recur, 2);
            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitProjectionChain(done);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(terminal);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
