using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_type narrows max(B, N div D) to [B,+inf] on
        // normal return. Its <= B successor has the singleton type B.
        private bool TryEmitClampedQuotient(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable size, Value: Expr.Call source },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable width, Value: Expr.Call
                            {
                                Function: AutoImportNames.Max, Arguments: [var low,
                            Expr.Binary { Operator: ErlangOperators.IntegerDivide, Left: Expr.Variable total, Right: var divisor } divide]
                            } maximum
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable count, Value: Expr.If
                            {
                                Clauses: [
                                { Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable first, Right: var high }, Body: var large },
                                {
                                    Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable second, Right: var limit },
                                    Body: Expr.Call
                                    {
                                        Function: AutoImportNames.Max, Arguments: [var baseValue,
                                Expr.Binary
                                        {
                                            Operator: ErlangOperators.IntegerDivide, Left: Expr.Variable bytes,
                                            Right: Expr.Variable block
                                        } split]
                                    } remaining
                                }
                    ]
                            }
                        },
                    Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y] }
                ]
                    }
                }]
                || !DistinctBindings(size, width, count) || total.Name != size.Name || bytes.Name != size.Name
                || first.Name != width.Name || second.Name != width.Name || block.Name != width.Name
                || x.Name != width.Name || y.Name != count.Name
                || !owner.ResolvesErlangBif(maximum) || !owner.ResolvesErlangBif(remaining)
                || !TryFoldSourceConstant(low, out var bound) || bound is not Integer floor
                || floor.Value <= 0 || floor.Value >= long.MaxValue
                || !TryFoldSourceConstant(high, out var upper) || !bound.Equals(upper)
                || !TryFoldSourceConstant(limit, out var lower) || !bound.Equals(lower)
                || !TryFoldSourceConstant(divisor, out var unit) || unit is not Integer { Value.Sign: > 0 }
                || !TryFoldSourceConstant(large, out var result) || !TryFoldSourceConstant(baseValue, out var minimum)
                || minimum is not Integer || ReadEntryCall(source, []) is not { } read)
            {
                return false;
            }

            EmitFrameAllocation(0, 0);
            EmitEntryCall(read);
            var at = CallLocation(source, location);
            Divide(divide, unit, 1);
            Clamp(bound, 1);
            int small = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, small);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: (long)floor.Value);
            owner.LiteralOperand(Term.I((long)floor.Value + 1));
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(result);
            owner.EmitFrameReturn(0);

            Mark(small);
            Divide(split, bound, 0);
            EmitOwnedRecordHeap(3, 1);
            Clamp(minimum, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(bound);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            return true;

            void Divide(Expr.Binary operation, Term value, int destination)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                if (destination == 0)
                {
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                owner.LiteralOperand(value);
                owner.Operand(XRegisterTag, destination);
            }

            void Clamp(Term value, int register)
            {
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Max, 2));
                owner.LiteralOperand(value);
                owner.EmitTypedRegister(register, IntegerTypeBits);
                owner.Operand(XRegisterTag, register);
            }
        }
    }
}
