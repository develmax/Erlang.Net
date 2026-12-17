using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ForwardedLimits(BoundRejection Small, BoundRejection Large, Term? Extra);

        private ForwardedLimits? ReadForwardedLimits(
            Expr body,
            Erlang.Pattern.Variable value,
            Erlang.Pattern.Variable low,
            Erlang.Pattern.Variable high,
            Erlang.Pattern.Variable? context
        )
        {
            if (body is not Expr.If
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
                || !MatchesBoundGuard(
                    min,
                    ErlangOperators.GreaterOrEqual,
                    value,
                    low
                )
                || !MatchesBoundGuard(
                    max,
                    ErlangOperators.LessOrEqual,
                    value,
                    high
                )
                || result.Name != value.Name || tested.Name != high.Name || alternate.Name != value.Name
                || !IsDefaultGuard(overGuard) || !IsDefaultGuard(underGuard))
            {
                return null;
            }

            Term? extra = null;
            if (context is null)
            {
                if (over is not Expr.Call { Arguments: [Expr.Literal first, var upper] } a
                    || under is not Expr.Call { Arguments: [Expr.Literal second, var lower] } b || !first.Value.Equals(second.Value))
                {
                    return null;
                }

                // The same constant substitutes the context parameter in
                // both calls. Match their remaining operands as usual.
                extra = first.Value;
                context = value;
                over = a with
                {
                    Arguments = [new Expr.Variable(value.Name), upper]
                };
                under = b with
                {
                    Arguments = [new Expr.Variable(value.Name), lower]
                };
            }

            if (ReadBoundRejection(
                under,
                context,
                value,
                low
            ) is not { } small
                || ReadBoundRejection(
                    over,
                    context,
                    value,
                    high
                ) is not { } large)
            {
                return null;
            }

            return new ForwardedLimits(small, large, extra);
        }

        private bool HasGuardedNumericInput(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                4,
                (caller, call) =>
                call.Arguments[0] is Expr.Variable value && caller.Clauses
                    .SelectMany(row => LocalFunctionEntries.Walk(row.Body))
                    .OfType<Expr.Case>()
                    .SelectMany(decision => decision.Clauses)
                    .Any(arm => ReferenceEquals(arm.Body, call) && arm.Guard is { } guard
                        && IsDirectStateBif(guard, AutoImportNames.IsInteger, value.Name))
            );

        private void EmitForwardedMinimum((long Lower, long Upper) minimum, int reject)
        {
            owner.Op(IsGreaterOrEqual, LabelTag, reject);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            if (minimum.Lower == minimum.Upper)
            {
                owner.LiteralOperand(Term.I(minimum.Lower));
            }
            else
            {
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    minimum.Lower,
                    minimum.Upper
                );
            }
        }

        private void EmitForwardedMaximum(
            long lower,
            (long Lower, long Upper) upper,
            int destination,
            bool invert = false,
            bool saved = false
        )
        {
            owner.Op(invert ? IsLess : IsGreaterOrEqual, LabelTag, destination);
            owner.EmitTypedRegister(
                saved ? 1 : 2,
                IntegerTypeBits,
                upper.Lower,
                upper.Upper,
                saved ? YRegisterTag : XRegisterTag
            );
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: lower);
        }

        private void EmitForwardedRejection(
            BoundRejection reject,
            bool small,
            Term? context,
            long? minimum,
            bool saved = false
        )
        {
            int live = saved ? 1 : context is null ? 4 : small && minimum.HasValue ? 1 : 3;
            EmitOwnedRecordHeap(4, live);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(reject.Reason);
            owner.Operand(XRegisterTag, 0);
            if (small && minimum is long limit)
            {
                owner.LiteralOperand(Term.I(limit));
            }
            else
            {
                owner.Operand(saved ? YRegisterTag : XRegisterTag, small || saved ? 1 : 2);
            }

            if (saved)
            {
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(reject.Target, 4, location);

                return;
            }

            if (context is null)
            {
                owner.MoveToX0(XRegisterTag, 3);
            }
            else
            {
                owner.EmitConstant(context, 0);
            }

            EmitPreparedTail(reject.Target, location);
        }

        private bool TryEmitForwardedLimits(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable low, Erlang.Pattern.Variable high, Erlang.Pattern.Variable context],
                    Guard: null, Body: Expr.If body
                }]
                || !DistinctBindings(
                    value,
                    low,
                    high,
                    context
                )
                || ReadForwardedLimits(
                    body,
                    value,
                    low,
                    high,
                    context
                ) is not { } plan
                || !HasGuardedNumericInput(function)
                || ReadForwardedColumnBounds(function, 1) is not { } min
                || ReadForwardedColumnBounds(function, 2) is not { } max)
            {
                return false;
            }

            int above = Label();
            int below = Label();
            long? constant = min.Lower == min.Upper ? min.Lower : null;
            EmitForwardedMinimum(min, below);
            EmitForwardedMaximum(min.Lower, max, above);
            owner.instructions.WriteByte(Return);
            Mark(above);
            EmitForwardedRejection(
                plan.Large,
                false,
                null,
                constant
            );
            Mark(below);
            EmitForwardedRejection(
                plan.Small,
                true,
                null,
                constant
            );

            return true;
        }

        private bool TryEmitProjectedLimits(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable low, Erlang.Pattern.Variable high],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable tested, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable pos, Erlang.Pattern.Variable a] }],
                            Guard: var tagType, Body: var tagged
                        },
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable second, Erlang.Pattern.Variable line, Erlang.Pattern.Variable b] }],
                            Guard: null, Body: Expr.Call fallback
                        },
                        { Patterns: [Erlang.Pattern.Variable c], Guard: var type, Body: var scalar },
                        {
                            Patterns: [Erlang.Pattern.Variable d], Guard: null, Body: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable raw, Expr.Variable left, Expr.Variable right, var last
                        ]
                            } other
                        }
                    ]
                    }
                }]
                || !DistinctBindings(
                    input,
                    low,
                    high,
                    pos,
                    a
                ) || !IndependentVariables(
                    [],
                    input,
                    low,
                    high,
                    first,
                    pos,
                    a
                )
                || !DistinctBindings(
                    input,
                    low,
                    high,
                    line,
                    b
                ) || !IndependentVariables(
                    [],
                    input,
                    low,
                    high,
                    second,
                    line,
                    b
                )
                || !DistinctBindings(
                    input,
                    low,
                    high,
                    c
                ) || !DistinctBindings(
                    input,
                    low,
                    high,
                    d
                )
                || input.Name != tested.Name || !IsUnaryBif(tagType, AutoImportNames.IsInteger, a) || !IsUnaryBif(type, AutoImportNames.IsInteger, c)
                || ReadForwardedLimits(
                    tagged,
                    a,
                    low,
                    high,
                    pos
                ) is not { } nested
                || ReadForwardedLimits(
                    scalar,
                    c,
                    low,
                    high,
                    null
                ) is not { } plain
                || !HasOrdinaryClosedTryTarget(fallback) || !MatchesVariables(
                    fallback.Arguments,
                    b,
                    low,
                    high,
                    line
                )
                || !HasOrdinaryClosedTryTarget(other) || raw.Name != d.Name || left.Name != low.Name || right.Name != high.Name
                || !TryFoldSourceConstant(last, out var extra)
                || ReadForwardedColumnBounds(function, 1) is not { } min
                || ReadForwardedColumnBounds(function, 2) is not { } max)
            {
                return false;
            }

            int small = Label();
            int invalid = Label();
            int direct = Label();
            int valid = Label();
            int largeScalar = Label();
            int smallScalar = Label();
            int invalidScalar = Label();
            long? constant = min.Lower == min.Upper ? min.Lower : null;
            owner.EmitTupleCheck(0, 3, direct);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTuplePart(0, 2, 0);
            EmitProjectionTest(IsInteger, 0, invalid);
            EmitForwardedMinimum(min, small);
            EmitForwardedMaximum(
                min.Lower,
                max,
                valid,
                invert: true
            );
            EmitForwardedRejection(
                nested.Large,
                false,
                null,
                constant
            );
            Mark(small);
            EmitForwardedRejection(
                nested.Small,
                true,
                null,
                constant
            );
            Mark(invalid);
            EmitPreparedTail(fallback, location);
            Mark(direct);
            EmitProjectionTest(IsInteger, 0, invalidScalar);
            EmitForwardedMinimum(min, smallScalar);
            EmitForwardedMaximum(min.Lower, max, largeScalar);
            Mark(valid);
            owner.instructions.WriteByte(Return);
            Mark(largeScalar);
            EmitForwardedRejection(
                plain.Large,
                false,
                plain.Extra,
                constant
            );
            Mark(smallScalar);
            EmitForwardedRejection(
                plain.Small,
                true,
                plain.Extra,
                constant
            );
            Mark(invalidScalar);
            owner.EmitConstant(extra, 3);
            EmitPreparedTail(other, location);

            return true;
        }
    }
}
