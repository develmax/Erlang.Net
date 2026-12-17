using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A wrapper forwards a singleton limit into a counted loop. Widen
        // the initial counter at the back edge and meet it with the strict
        // upper bound only on the retry path.
        private bool TryEmitCountedRetry(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable a, Expr.Variable b, Expr.Literal { Value: Integer seed }, Expr.Variable bound]
                    } enter,
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable limit]
                } row
            ] || !HasUnconditionalParameters(row) || a.Name != first.Name || b.Name != second.Name || bound.Name != limit.Name
                || !entries.TryGetValue((enter.Function, 4), out int entry) || owner.IsDeclaredNative((enter.Function, 4))
                || !ReadForwardedBound(function, out var maximum))
            {
                return false;
            }

            owner.EmitConstant(maximum, 3);
            owner.EmitConstant(seed, 2);
            EmitTailLocal(entry, 4, null);

            return true;
        }

        private bool ReadForwardedBound(FunctionDefinition wrapper, out Integer bound)
        {
            Integer? constant = null;
            bool valid = !owner.IsDeclaredNative((wrapper.Name, wrapper.Arity))
                && HasOnlyLocalCalls(
                    wrapper,
                    3,
                    (_, call) =>
                {
                    if (call.Arguments[^1] is not Expr.Literal { Value: Integer limit }
                        || constant is not null && !constant.Equals(limit))
                    {
                        return false;
                    }

                    constant = limit;

                    return true;
                }
                );
            bound = constant!;

            return valid && constant is not null;
        }

        private bool TryEmitCountedLoop(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second,
                        Erlang.Pattern.Variable count, Erlang.Pattern.Variable limit],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        {
                            Patterns: [var pattern], Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Less,
                                Left: Expr.Variable counter, Right: Expr.Variable bound
                            },
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Call
                                {
                                    Arguments: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Multiply,
                                        Left: Expr.Literal { Value: Integer scale }, Right: Expr.Variable value
                                    } multiply]
                                } effect,
                                Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable x, Expr.Variable y,
                                    Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Variable current,
                                        Right: Expr.Literal { Value: Integer step }
                                    } add, Expr.Variable end]
                                } recurse
                            ]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable returned }
                    ]
                    }
                }
            ] || !DistinctBindings(
                first,
                second,
                count,
                limit,
                other
            ) || returned.Name != other.Name
                || counter.Name != count.Name || bound.Name != limit.Name || value.Name != count.Name
                || step.Value <= 0 || !MatchesVariables(query.Arguments, first, second)
                || x.Name != first.Name || y.Name != second.Name || current.Name != count.Name || end.Name != limit.Name
                || pattern is not Erlang.Pattern.Tuple || ReadClosedPattern(pattern) is not { } key || recurse.Function != function.Name
                || !BindColumnCall(ref query) || !BindColumnCall(ref effect) || owner.IsDeclaredNative((function.Name, 4))
                || !entries.TryGetValue((function.Name, 4), out int entry))
            {
                return false;
            }

            Integer? minimum = null;
            Integer? maximum = null;
            if (!HasOnlyLocalCalls(
                function,
                4,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, recurse))
                    {
                        return true;
                    }

                    if (caller.Clauses is not [{ Guard: null, Body: Expr.Call start, Patterns: [_, _, Erlang.Pattern.Variable last] } wrapper]
                        || !HasUnconditionalParameters(wrapper) || !ReferenceEquals(site, start)
                        || site.Arguments is not [_, _, Expr.Literal { Value: Integer initial }, Expr.Variable forwarded]
                        || last.Name != forwarded.Name || !ReadForwardedBound(caller, out var high)
                        || minimum is not null && !minimum.Equals(initial) || maximum is not null && !maximum.Equals(high))
                    {
                        return false;
                    }

                    minimum = initial;
                    maximum = high;

                    return true;
                }
            ) || minimum is null || maximum is null || minimum.Value < 0 || maximum.Value > int.MaxValue
                || minimum.Value + step.Value >= maximum.Value)
            {
                return false;
            }

            long low = (long)minimum.Value;
            long high = (long)maximum.Value - 1;
            int done = Label();
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var at = EmitBranchCall(query, location);
            owner.Op(ExactEqualTest, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key);
            owner.Op(IsGreaterOrEqual, LabelTag, done);
            owner.LiteralOperand(Term.I(high));
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                low,
                null,
                YRegisterTag
            );
            EmitCursorArithmetic(multiply, 0, ref at);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                low,
                high,
                YRegisterTag
            );
            owner.LiteralOperand(scale);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(effect, at);
            EmitCursorArithmetic(add, 0, ref at);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                low,
                high,
                YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(maximum, 3);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(entry, 4, 3);
            Mark(done);
            owner.EmitFrameReturn(3);

            return true;
        }
    }
}
