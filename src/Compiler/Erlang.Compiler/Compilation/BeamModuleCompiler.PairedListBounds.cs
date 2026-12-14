using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasBoundedPairListEntries(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                site.Arguments[0] is Expr.Variable input && HasGuardedArgument(
                    caller,
                    site,
                    1,
                    AutoImportNames.IsList
                )
                && caller.Clauses.Any(row => HasUnshadowedInvocation(row, site)
                    && LocalFunctionEntries.Walk(row.Body).OfType<Expr.Case>().Any(decision =>
                        decision.Clauses.Any(arm => HasUnshadowedInvocation(arm, site)
                            && arm.Patterns.Any(pattern => AliasOfTuple(pattern, input.Name, 2)))))
            );

        private void EmitKnownCursorLength(Expr.Call length, int target)
        {
            owner.EmitCallLine(length, owner.lastEmittedLine);
            EmitSizeInstruction(length.Function, 0, 4);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            owner.Operand(XRegisterTag, target);
        }

        private void EmitCursorLengthValue(int register) =>
            owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );

        private void EmitMeasuredBound(int bound, int reject, bool upper)
        {
            owner.Op(IsLess, LabelTag, reject);
            if (upper)
            {
                owner.Operand(XRegisterTag, bound);
                EmitCursorLengthValue(4);
            }
            else
            {
                EmitCursorLengthValue(4);
                owner.Operand(XRegisterTag, bound);
            }
        }

        private Action? ReadMeasuredTripleResult(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable tag,
            params Erlang.Pattern.Variable[] bound
        )
        {
            if (body is not Expr.Sequence { Items: [var producer, var consumer] }
                || ReadCountedTripleTail(
                    producer,
                    consumer,
                    input,
                    tag,
                    bound
                ) is not { } finish)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                owner.MoveToX0(XRegisterTag, 1);
                finish();
            };
        }

        private Action? ReadMeasuredInterval(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable below] },
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable above, Erlang.Pattern.Variable limit] }]
                    },
                    Erlang.Pattern.Variable input, Erlang.Pattern.Variable tag], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable count, Value: Expr.Call length },
                        Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable x, Right: Expr.Variable high },
                                Patterns: [Erlang.Pattern.Variable first], Body: var excessive
                            },
                            { Guard: { } gap, Patterns: [Erlang.Pattern.Variable second], Body: var excluded },
                            { Guard: null, Patterns: [var fallback], Body: var result }]
                        }]
                    }
                }
                || !DistinctBindings(
                    input,
                    tag,
                    below,
                    above,
                    limit,
                    count
                )
                || !IndependentVariables(
                    [ignored, first],
                    input,
                    tag,
                    below,
                    above,
                    limit,
                    count
                ) || IsWildcard(first)
                || !IndependentVariables(
                    [ignored, second],
                    input,
                    tag,
                    below,
                    above,
                    limit,
                    count
                ) || IsWildcard(second)
                || !IsEffectWildcard(fallback) || !IsUnaryBif(length, AutoImportNames.Length, input)
                || selector.Name != count.Name || x.Name != first.Name || high.Name != limit.Name
                || ReadConjuncts(gap) is not [
                    Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable y, Right: Expr.Variable left },
                    Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable z, Right: Expr.Variable right }]
                || y.Name != second.Name || z.Name != second.Name || left.Name != below.Name || right.Name != above.Name
                || ReadTaggedMeasureFailure(
                    excessive,
                    count,
                    4,
                    (limit, 5)
                ) is not { } reject
                || ReadTaggedMeasureFailure(
                    excluded,
                    count,
                    4,
                    (below, 3),
                    (above, 0)
                ) is not { } rejectGap
                || ReadMeasuredTripleResult(
                    result,
                    input,
                    tag,
                    ignored,
                    below,
                    above,
                    limit,
                    count
                ) is not { } emit)
            {
                return null;
            }

            return () =>
            {
                int check = Label();
                int ok = Label();
                EmitKnownCursorLength(length, 4);
                owner.EmitTuplePart(0, 1, 5);
                EmitMeasuredBound(5, check, true);
                reject();
                Mark(check);
                owner.EmitTuplePart(3, 1, 3);
                EmitMeasuredBound(3, ok, true);
                owner.EmitTuplePart(0, 0, 0);
                EmitMeasuredBound(0, ok, false);
                rejectGap();
                Mark(ok);
                emit();
            };
        }

        private bool TryEmitPairedListBounds(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [var paired,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable min, Erlang.Pattern.Variable max]
                    }, Erlang.Pattern.Variable input, Erlang.Pattern.Variable tag],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable count, Value: Expr.Call length },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable x, Right: Expr.Variable high },
                                Body: var excessive
                            },
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable y, Right: Expr.Variable low },
                                Body: var insufficient
                            },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var result }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    min,
                    max,
                    input,
                    tag,
                    count
                ) || x.Name != count.Name || y.Name != count.Name
                || high.Name != max.Name || low.Name != min.Name || !IsUnaryBif(length, AutoImportNames.Length, input)
                || ReadMeasuredInterval(paired) is not { } intervals || !HasBoundedPairListEntries(function)
                || ReadTaggedMeasureFailure(
                    excessive,
                    count,
                    4,
                    (max, 0)
                ) is not { } reject
                || (ReadTaggedMeasureFailure(
                    insufficient,
                    count,
                    4,
                    (min, 3)
                )
                    ?? ReadTaggedMeasureFailure(
                        insufficient,
                        count,
                        4,
                        (max, 0)
                    )) is not { } tooShort
                || ReadMeasuredTripleResult(
                    result,
                    input,
                    tag,
                    min,
                    max,
                    count
                ) is not { } emit)
            {
                return false;
            }

            int scalar = Label();
            int testLow = Label();
            int ready = Label();
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleCheck(3, 2, scalar);
            owner.EmitTupleCheck(0, 2, scalar);
            intervals();
            Mark(scalar);
            EmitKnownCursorLength(length, 4);
            EmitMeasuredBound(0, testLow, true);
            reject();
            Mark(testLow);
            EmitMeasuredBound(3, ready, false);
            tooShort();
            Mark(ready);
            emit();

            return true;
        }
    }
}
