using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedReduction(
            Expr.Match Match,
            Expr.Call Source,
            (Expr.Binary Scale, Expr.Binary? Combine)[] Parts
        );

        private ProjectedReduction? ReadProjectedReduction(FunctionDefinition function)
        {
            if (function.Arity != 0 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 0))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns.Count: 0, Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Call { Arguments.Count: 0 } source } match,
                    var expression]
                        }
                    }]
                || tuple.Items.Count < 2 || !IndependentVariables(tuple.Items) || !TryResolveOrdinaryCallTarget(source, out _))
            {
                return null;
            }

            var parts = new (Expr.Binary Scale, Expr.Binary? Combine)[tuple.Items.Count];
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                Expr.Binary? combine = null;
                Expr field = expression;
                if (i > 0)
                {
                    if (expression is not Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus } merge)
                    {
                        return null;
                    }
                    combine = merge;
                    field = merge.Right;
                    expression = merge.Left;
                }
                if (field is not Expr.Binary { Left: Expr.Variable operand, Right: Expr.Literal { Value: Integer } } scale
                    || !IsRegisterArithmeticOperator(scale.Operator) || scale.Operator == ErlangOperators.Divide
                    || tuple.Items[i] is not Erlang.Pattern.Variable variable || IsWildcard(variable) || operand.Name != variable.Name)
                {
                    return null;
                }

                parts[i] = (scale, combine);
            }

            return new(match, source, parts);
        }

        private bool TryEmitProjectedReduction(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null)
            {
                return false;
            }

            if (ReadProjectedReduction(function) is { } plan)
            {
                int bad = Label();
                EmitFrameAllocation(0, 0);
                var at = EmitBranchCall(plan.Source, location);
                owner.EmitTupleCheck(0, plan.Parts.Length, bad);
                int type = 0;
                for (int i = 0; i < plan.Parts.Length; i++)
                {
                    var (scale, combine) = plan.Parts[i];
                    bool last = i == plan.Parts.Length - 1;
                    int field = last ? 0 : i == 0 ? 1 : 2;
                    int live = last || i == 0 ? 2 : 3;
                    owner.EmitTuplePart(0, i, field);
                    var steps = new List<RegisterArithmeticStep>
                    {
                        new(
                            scale,
                            new(field),
                            new(-1, ((Expr.Literal)scale.Right).Value),
                            live,
                            field
                        )
                    };
                    int valueType = IsIntegerRegisterArithmetic(scale.Operator) ? IntegerTypeBits : NumberTypeBits;
                    if (combine is not null)
                    {
                        steps.Add(new(
                            combine,
                            new(1, Type: type),
                            new(field, Type: valueType),
                            live,
                            last ? 0 : 1
                        ));
                    }
                    type = type == NumberTypeBits ? NumberTypeBits : valueType;
                    at = EmitRegisterArithmetic(new(steps, [], new HashSet<int>()), at);
                }
                owner.EmitFrameReturn(0);
                EmitRowFailure(
                    bad,
                    plan.Match,
                    XRegisterTag,
                    0
                );

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable target, Erlang.Pattern.Variable origin],
                    Body: Expr.Case
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Minus, Left: Expr.Variable left,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments.Count: 0
                                } read, Right: Expr.Variable right
                            } elapsed
                        } difference,
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable value], Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Greater,
                                Left: Expr.Variable checkedValue, Right: Expr.Literal { Value: Integer bound }
                            }, Body: Expr.Variable answer
                        },
                        { Guard: null, Patterns: [var rest], Body: Expr.Literal fallback }]
                    }
                }]
                || !DistinctBindings(target, origin, value) || !IndependentVariables([rest], target, origin)
                || target.Name != left.Name || origin.Name != right.Name || value.Name != answer.Name
                || checkedValue.Name != target.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || !localFunctions.TryGetValue((read.Function, 0), out var producer)
                || ReadProjectedReduction(producer) is not { } reduction)
            {
                return false;
            }

            int resultType = reduction.Parts.All(part => IsIntegerRegisterArithmetic(part.Scale.Operator))
                ? IntegerTypeBits : NumberTypeBits;
            int other = Label();
            EmitBranchFrame(2, 0);
            var start = EmitBranchCall(read, location);
            EmitRegisterArithmetic(
                new(
                    [
                new(
                    elapsed,
                    new(0, Type: resultType),
                    new(0, RegisterTag: YRegisterTag),
                    1,
                    0
                ),
                new(
                    difference,
                    new(1, RegisterTag: YRegisterTag),
                    new(0, Type: NumberTypeBits),
                    1,
                    0
                )
            ],
                    [],
                    new HashSet<int>()
                ),
                start
            );
            owner.Op(IsLess, LabelTag, other);
            owner.LiteralOperand(bound);
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            owner.EmitFrameReturn(2);
            Mark(other);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
