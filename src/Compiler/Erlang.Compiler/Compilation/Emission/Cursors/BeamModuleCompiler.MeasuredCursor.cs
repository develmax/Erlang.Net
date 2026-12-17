using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMeasuredCursor(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable tail, Erlang.Pattern.Variable buffer, Erlang.Pattern.Variable line,
                    Erlang.Pattern.Variable column, Erlang.Pattern.Variable start, Erlang.Pattern.Variable list], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable size, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus,
                                Left: Expr.Variable lhs, Right: Expr.Variable rhs
                            } measure
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable text, Value: Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Variable data, Expr.Literal mode] } convert] } finish },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.List
                            {
                                Items: [Expr.Tuple
                                {
                                    Items: [Expr.Variable row,
                            Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable pos, Right: Expr.Literal amount } offset,
                            Expr.Variable n, Expr.Variable value]
                                }], Tail: Expr.Variable acc
                            }
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable input, Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable index, Right: Expr.Literal step } advance,
                            Expr.Literal initial, Expr.Literal mark, Expr.Variable next]
                        } loop]
                    }
                    }]
                || !DistinctBindings(
                    tail,
                    buffer,
                    line,
                    column,
                    start,
                    list,
                    size,
                    text,
                    result
                )
                || lhs.Name != column.Name || rhs.Name != start.Name || data.Name != buffer.Name || row.Name != line.Name
                || pos.Name != column.Name || n.Name != size.Name || value.Name != text.Name || acc.Name != list.Name
                || input.Name != tail.Name || index.Name != line.Name || next.Name != result.Name
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !HasOrdinaryClosedTryTarget(loop) || ReadCursorRange(function, 2) is not { } range
                || ReadCursorRange(function, 3) is not { } first || ReadCursorRange(function, 4) is not { } second)
            {
                return false;
            }

            var at = location;
            EmitCursorArithmetic(measure, 6, ref at);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                first.Lower,
                first.Upper
            );
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                second.Lower,
                second.Upper
            );
            owner.Operand(XRegisterTag, 4);
            int[] saved = [4, 5, 3, 2, 0];
            EmitFrameAllocation(6, saved.Length);
            for (int i = 0; i < saved.Length; i++)
            {
                SaveOutgoingX(saved[i], i);
            }

            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(mode.Value, 1);
            at = EmitBranchCall(convert, at);
            at = EmitBranchCall(finish, at);
            EmitCursorArithmetic(offset, 1, ref at);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                first.Lower,
                first.Upper,
                YRegisterTag
            );
            owner.LiteralOperand(amount.Value);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(5 + ConsHeapWords, 2);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitCursorArithmetic(advance, 1, ref at);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                range.Lower,
                range.Upper,
                YRegisterTag
            );
            owner.LiteralOperand(step.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(mark.Value, 3);
            owner.EmitConstant(initial.Value, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.MoveToX0(YRegisterTag, 4);
            EmitBranchTail(loop, saved.Length, at);

            return true;
        }
    }
}
