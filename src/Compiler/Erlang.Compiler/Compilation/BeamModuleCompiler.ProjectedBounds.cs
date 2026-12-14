using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoundRejection(Expr.Call Target, Term Reason);

        private BoundRejection? ReadBoundRejection(
            Expr body,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable actual,
            Erlang.Pattern.Variable limit
        )
        {
            if (body is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable pos, Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable value, Expr.Variable bound] }
                ]
                } reject || !HasOrdinaryClosedTryTarget(reject) || context.Name != pos.Name
                || actual.Name != value.Name || bound.Name != limit.Name)
            {
                return null;
            }

            return new BoundRejection(reject, tag.Value);
        }

        private bool MatchesBoundGuard(
            Expr? guard,
            string op,
            Erlang.Pattern.Variable value,
            Erlang.Pattern.Variable bound
        ) =>
            guard is Expr.Binary
            {
                Operator: ErlangOperators.AndAlso, Left: var type,
                Right: Expr.Binary { Left: Expr.Variable input, Right: Expr.Variable limit } test
            } && test.Operator == op && input.Name == value.Name && limit.Name == bound.Name
            && IsUnaryBif(type, AutoImportNames.IsInteger, bound);

        private bool TryEmitProjectedBounds(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses.Count != 3
                || function.Clauses[0] is not
                {
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable context, Erlang.Pattern.Variable number] },
                        Erlang.Pattern.Variable low, Erlang.Pattern.Variable high
                    ], Guard: var type, Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: var min, Body: Expr.If
                            {
                                Clauses: [
                                { Guard: var max, Body: Expr.Variable result },
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested,
                                        Right: Expr.Literal { Value: Atom }
                                    }, Body: Expr.Variable alternate
                                },
                                { Guard: var overGuard, Body: var over }
                            ]
                            }
                        },
                        { Guard: var underGuard, Body: var under }
                    ]
                    }
                }
                || !IndependentVariables(
                    [],
                    unused,
                    context,
                    number,
                    low,
                    high
                ) || !DistinctBindings(
                    context,
                    number,
                    low,
                    high
                )
                || !IsUnaryBif(type, AutoImportNames.IsInteger, number) || !MatchesBoundGuard(
                    min,
                    ErlangOperators.GreaterOrEqual,
                    number,
                    low
                )
                || !MatchesBoundGuard(
                    max,
                    ErlangOperators.LessOrEqual,
                    number,
                    high
                )
                || result.Name != number.Name || tested.Name != high.Name || alternate.Name != number.Name
                || !IsDefaultGuard(overGuard) || !IsDefaultGuard(underGuard)
                || ReadBoundRejection(
                    under,
                    context,
                    number,
                    low
                ) is not { } small
                || ReadBoundRejection(
                    over,
                    context,
                    number,
                    high
                ) is not { } large)
            {
                return false;
            }

            if (function.Clauses[1] is not
                {
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable line, Erlang.Pattern.Variable text] },
                        Erlang.Pattern.Variable left, Erlang.Pattern.Variable right
                    ], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Call length, Right: Expr.Literal { Value: Integer cutoff }
                        }
                    } decision
                }
                || !DistinctBindings(
                    tag,
                    line,
                    text,
                    left,
                    right
                ) || !IsUnaryBif(length, AutoImportNames.Length, text)
                || cutoff.Value < 0 || cutoff.Value >= ListLengthTypeMaximum || !ReadBooleanBranches(decision, out var abort, out var parse)
                || ReadBoundRejection(
                    abort,
                    line,
                    text,
                    right
                ) is not { } longInput
                || longInput.Target.Function != large.Target.Function || !longInput.Reason.Equals(large.Reason)
                || parse is not Expr.Case
                {
                    Value: Expr.Catch { Operand: Expr.Call decode }, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable extra] }],
                        Guard: null, Body: Expr.Call
                        {
                            Arguments: [
                                Expr.Variable source, Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable original] }
                            ]
                        } reject
                    },
                    {
                        Patterns: [Erlang.Pattern.Variable converted], Guard: var check, Body: Expr.Call
                        {
                            Arguments: [Expr.Tuple replacement, Expr.Variable minAgain, Expr.Variable maxAgain]
                        } repeat
                    }
                    ]
                }
                || !IsUnaryBif(decode, AutoImportNames.ListToInteger, text)
                || !IndependentVariables(
                    [],
                    tag,
                    line,
                    text,
                    left,
                    right,
                    extra
                )
                || !DistinctBindings(
                    tag,
                    line,
                    text,
                    left,
                    right,
                    converted
                ) || !IsUnaryBif(check, AutoImportNames.IsInteger, converted)
                || !HasOrdinaryClosedTryTarget(reject) || source.Name != line.Name || original.Name != text.Name
                || !MatchesVariables(
                    replacement.Items,
                    tag,
                    line,
                    converted
                ) || minAgain.Name != left.Name || maxAgain.Name != right.Name
                || !HasOrdinaryClosedTryTarget(repeat) || repeat.Function != function.Name)
            {
                return false;
            }

            if (function.Clauses[2] is not
                {
                    Patterns: [Erlang.Pattern.Variable scalar, Erlang.Pattern.Variable start, Erlang.Pattern.Variable end],
                    Guard: null, Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Tuple { Items: [Expr.Literal first, Expr.Literal second, Expr.Variable payload] },
                        Expr.Variable begin, Expr.Variable finish
                    ]
                    } wrap
                }
                || !DistinctBindings(scalar, start, end) || scalar.Name != payload.Name || start.Name != begin.Name || end.Name != finish.Name
                || wrap.Function != function.Name || !HasOrdinaryClosedTryTarget(wrap)
                || ReadForwardedColumnBounds(function, 1) is not { } lower || ReadForwardedColumnBounds(function, 2) is not { } upper)
            {
                return false;
            }

            // Both limits are closed integer domains. The atom arm of
            // the inner conditional is unreachable, including on retries.
            int below = Label();
            int stringValue = Label();
            int above = Label();
            int convert = Label();
            int caught = Label();
            int convertedValue = Label();
            int scalarValue = Label();
            int bad = Label();
            owner.EmitTupleCheck(0, 3, scalarValue);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTuplePart(0, 2, 4);
            EmitProjectionTest(IsInteger, 4, stringValue);
            owner.Op(IsGreaterOrEqual, LabelTag, below);
            owner.EmitTypedRegister(4, IntegerTypeBits);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                lower.Lower,
                lower.Upper
            );
            owner.Op(IsGreaterOrEqual, LabelTag, above);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                upper.Lower,
                upper.Upper
            );
            owner.EmitTypedRegister(4, IntegerTypeBits, lower: lower.Lower);
            owner.MoveToX0(XRegisterTag, 4);
            owner.instructions.WriteByte(Return);
            Mark(below);
            Reject(small, 1);
            Mark(stringValue);
            owner.EmitCallLine(length, default);
            EmitReductionLength(
                0,
                5,
                4,
                5
            );
            owner.Op(IsGreaterOrEqual, LabelTag, convert);
            owner.EmitTypedRegister(
                5,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(Term.I((long)cutoff.Value + 1));
            Mark(above);
            Reject(large, 2);
            Mark(convert);
            EmitFrameAllocation(5, 6);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.Op(CatchEnter, YRegisterTag, 5);
            owner.Operand(LabelTag, caught);
            owner.MoveToX0(XRegisterTag, 4);
            owner.EmitCallLine(decode, CallLocation(length, location));
            owner.Op(ExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, decode.Function, 1));
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 5);
            EmitProjectionTest(IsTaggedTuple, 0, convertedValue);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(marker);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(reason.Value);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(reject, 6, location);
            Mark(convertedValue);
            EmitProjectionTest(IsInteger, 0, bad);
            EmitOwnedRecordHeap(4, 1);
            EmitSavedTuplePart(
                4,
                0,
                XRegisterTag,
                1
            );
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 1),
                (YRegisterTag, 0),
                (XRegisterTag, 0)
            );
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            EmitProtectedProjectionTail(repeat, 6, location);
            Mark(scalarValue);
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(first.Value);
            owner.LiteralOperand(second.Value);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(wrap, location);
            Mark(bad);
            owner.EmitLine(CallLocation(decode, location));
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;

            void Reject(BoundRejection branch, int limit)
            {
                EmitOwnedRecordHeap(4, 5);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(branch.Reason);
                owner.Operand(XRegisterTag, 4);
                owner.Operand(XRegisterTag, limit);
                owner.MoveToX0(XRegisterTag, 3);
                EmitPreparedTail(branch.Target, location);
            }
        }
    }
}
