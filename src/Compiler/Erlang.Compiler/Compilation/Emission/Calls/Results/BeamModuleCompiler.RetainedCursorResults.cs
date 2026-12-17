using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {

        // Leading exceptions to a cursor can either depend on the
        // accumulator value or consume an extra item in the input.
        private Action<int>? ReadAccumulatorMarker(FunctionDefinition function, Clause first)
        {
            if (first is not { Guard: null, Patterns: [var special, var constant] }
                || ReadClosedListTree(constant) is not Cons marker || !HasProvenConsEntry(function, 1)
                || ReadCheckedListCell(special, first.Body) is not
                { Rejected: Expr.Tuple { Items: [Expr.Literal early, var original] } } one
                || !RebuildsListCell(original, one.Head, one.Tail)
                || ReadProjectedDiagnostic(one.Accepted, one.Head) is not { } diagnostic)
            {
                return null;
            }

            return normal =>
            {
                int stop = Label();
                owner.Op(ExactEqualTest, LabelTag, normal);
                owner.EmitTypedRegister(1, ConsTypeBits);
                owner.LiteralOperand(marker);
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                var at = EmitCheckedListCell(
                    one,
                    0,
                    stop,
                    2
                );
                EmitProjectedDiagnostic(diagnostic, at);

                Mark(stop);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(early.Value);
                owner.Operand(YRegisterTag, 1);
                owner.EmitFrameReturn(2);
            };
        }

        private Action<int>? ReadCursorMarker(FunctionDefinition function, Clause first, Clause last)
        {
            if (first is not { Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable accumulator] }
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal prefix, var item], Tail: Erlang.Pattern.Variable rest }
                || ReadCheckedListCell(new Erlang.Pattern.List([item], rest), first.Body) is not
                {
                    Accepted: Expr.Call
                    {
                        Arguments: [
                            Expr.Variable tail,
                            Expr.List { Items: [Expr.Variable added, Expr.Literal copy], Tail: Expr.Variable original }
                        ]
                    } step,
                    Rejected: Expr.Tuple { Items: [var finish, Expr.Variable unchanged] }
                } cell
                || !DistinctBindings(
                    whole,
                    accumulator,
                    cell.Head,
                    cell.Tail
                ) || !HasOrdinaryClosedTryTarget(step)
                || step.Function != function.Name || tail.Name != cell.Tail.Name || added.Name != cell.Head.Name
                || !copy.Value.Equals(prefix.Value) || original.Name != accumulator.Name || unchanged.Name != whole.Name
                || ReadProjectionChain(finish, accumulator.Name) is not { } calls
                || last is not
                {
                    Guard: null, Patterns: [AliasPattern fallback, Erlang.Pattern.Variable value],
                    Body: Expr.Tuple { Items: [var close, Expr.Variable retained] }
                }
                || !TryReadPatternAlias(fallback, out var saved, out var single) || !DistinctBindings(saved, value)
                || single is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal firstItem], Tail: { } ignored }
                || !firstItem.Value.Equals(prefix.Value) || !IsEffectWildcard(ignored) || retained.Name != saved.Name
                || ReadProjectionChain(close, value.Name) is not { } finalCalls)
            {
                return null;
            }

            return normal =>
            {
                int stop = Label();
                int singleItem = Label();
                owner.Op(ExactEqualTest, LabelTag, normal);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(prefix.Value);
                owner.EmitNonemptyList(3, singleItem);
                EmitFrameAllocation(4, 4);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                owner.EmitListParts(
                    3,
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                var at = EmitCheckedListCell(cell, 1, stop);
                EmitOwnedRecordHeap(4, 0);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(prefix.Value);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                ReloadOutgoingY(0, 0);
                EmitPreparedFrameTail(new EntryCall(
                    step,
                    null,
                    [],
                    []
                ), at, 4);

                Mark(stop);
                EmitRetainedCursorExit(calls, at);

                Mark(singleItem);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                EmitCursorResult(finalCalls, location, true);
            };
        }

        private bool TryEmitRetainedCursorResults(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                _, ..,
                { Guard: null, Patterns: [var general, Erlang.Pattern.Variable rest] } next,
                {
                    Guard: null, Patterns: [var end, Erlang.Pattern.Variable final],
                    Body: Expr.Tuple { Items: [var close, var empty] }
                }
            ])
            {
                return false;
            }

            Erlang.Pattern.Variable? alias = null;
            if (general is AliasPattern pair)
            {
                if (!TryReadPatternAlias(pair, out var saved, out general))
                {
                    return false;
                }
                alias = saved;
            }

            if (ReadCheckedListCell(general, next.Body) is not
                {
                    Accepted: Expr.Call { Arguments: [Expr.Variable tail, var push] } step,
                    Rejected: Expr.Tuple { Items: [var finish, var unchanged] }
                } many
                || !DistinctBindings(many.Head, many.Tail, rest)
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name
                || tail.Name != many.Tail.Name || !RebuildsListCell(push, many.Head, rest)
                || (alias is null ? !RebuildsListCell(unchanged, many.Head, many.Tail)
                    : !DistinctBindings(
                        alias,
                        many.Head,
                        many.Tail,
                        rest
                    ) || unchanged is not Expr.Variable same || same.Name != alias.Name)
                || ReadProjectionChain(finish, rest.Name) is not { } partialResult
                || !IsEmptyListPattern(end) || IsWildcard(final) || !IsNilExpression(empty)
                || ReadProjectionChain(close, final.Name) is not { } finalResult)
            {
                return false;
            }

            var emit = function.Clauses.Count switch
            {
                3 => ReadAccumulatorMarker(function, function.Clauses[0]),
                4 => ReadCursorMarker(function, function.Clauses[0], function.Clauses[1]),
                _ => null
            };
            if (emit is null)
            {
                return false;
            }

            int normal = Label();
            int done = Label();
            int nil = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            emit(normal);
            Mark(normal);
            EmitFrameAllocation(4, 4);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            var at = EmitCheckedListCell(
                many,
                0,
                done,
                2
            );
            EmitRetainedListCons(0, 2, 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                step,
                null,
                [],
                []
            ), at, 4);

            Mark(done);
            EmitRetainedCursorExit(partialResult, at);

            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitCursorResult(finalResult, location, false);

            return true;
        }

        private void EmitRetainedCursorExit(EntryCall[] calls, BeamSourceLocation previous)
        {
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(3, 1);
            EmitCursorResult(calls, previous, true);
        }

        private void EmitCursorResult(EntryCall[] calls, BeamSourceLocation previous, bool retained)
        {
            EmitProjectionChain(calls, previous);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            if (retained)
            {
                owner.Operand(YRegisterTag, 0);
            }
            else
            {
                owner.LiteralOperand(Nil.Value);
            }
            owner.EmitFrameReturn(retained ? 1 : 0);
        }
    }
}
