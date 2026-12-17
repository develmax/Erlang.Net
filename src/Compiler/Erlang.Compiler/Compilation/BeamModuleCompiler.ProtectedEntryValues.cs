using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_opt:shrink_try and beam_ssa_codegen:cg_try. The
        // parameters die at the call if neither successor refers to them.
        // Only the try tag then crosses the call. On success the value is
        // in X0 and on the landing edge class/reason/trace are X0/X1/X2.
        private bool TryEmitProtectedEntryValues(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null } clause] || !IndependentVariables(clause.Patterns))
            {
                return false;
            }

            var protectedBody = clause.Body;
            Dictionary<string, Term>? constants = null;
            if (protectedBody is Expr.Sequence { Items: [_, .., Expr.Try last] } prefix)
            {
                constants = ReadConstantBindings(clause, prefix);
                if (constants is null)
                {
                    return false;
                }

                protectedBody = last;
            }

            if (protectedBody is not Expr.Try
                {
                    After: null, Body: var body, Clauses: var success,
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        var category, var reason, Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    ]
                            }], Body: var recover
                        }]
                })
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().Select(input => input.Name).ToArray();
            Atom? kind = category is Erlang.Pattern.Literal { Value: Atom atom } ? atom : null;
            if (kind is null && !IsWildcard(category)
                || kind is not null && kind.Name is not (ErlangExceptionClasses.Error or ErlangExceptionClasses.Throw or ErlangExceptionClasses.Exit))
            {
                return false;
            }

            Term? filter = null;
            string? binding = null;
            if (reason is Erlang.Pattern.Variable variable)
            {
                if (!IsWildcard(variable))
                {
                    if (parameters.Contains(variable.Name) || constants?.ContainsKey(variable.Name) == true)
                    {
                        return false;
                    }

                    binding = variable.Name;
                }
            }
            else if (reason is Erlang.Pattern.Literal { Value: Atom tag })
            {
                filter = tag;
            }
            else
            {
                return false;
            }

            Action? errorResult = ReadProtectedValue(recover, binding, 1);
            if (errorResult is null)
            {
                return false;
            }

            while (body is Expr.Block nested)
            {
                body = nested.Body;
            }

            Action? normalResult;
            Expr.Call call;
            if (body is Expr.Call direct)
            {
                call = direct;
                if (success.Count == 0)
                {
                    normalResult = () => owner.EmitFrameReturn(1);
                }
                else if (success is [{ Guard: null, Patterns: [Erlang.Pattern.Variable output], Body: var next }]
                    && (IsWildcard(output) || !parameters.Contains(output.Name) && constants?.ContainsKey(output.Name) != true))
                {
                    normalResult = ReadProtectedValue(next, IsWildcard(output) ? null : output.Name, 0);
                }
                else
                {
                    return false;
                }
            }
            else if (success.Count == 0 && body is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Call nestedCall] })
            {
                call = nestedCall;
                normalResult = () =>
                {
                    EmitOwnedRecordHeap(3, 1);
                    EmitWrappedResponse(wrapper, 1);
                };
            }
            else if (success.Count == 0 && body is Expr.Sequence { Items: [Expr.Call ignored, var result] })
            {
                call = ignored;
                normalResult = ReadProtectedValue(result, null, 0);
            }
            else
            {
                return false;
            }

            if (constants is not null)
            {
                call = call with
                {
                    Arguments = call.Arguments.Select(argument =>
                        AttributeLiteral.TryNormalizeConstant(argument, out var value, constants)
                            ? new Expr.Literal(value)
                            : argument).ToArray()
                };
            }

            if (normalResult is null || call.Arguments.Count >= FirstReservedXRegister
                || ReadEntryCall(call, parameters, allowProtectedClockConversion: true) is not { } entry)
            {
                return false;
            }

            int landing = Label();
            int propagate = kind is null && filter is null ? 0 : Label();
            EmitFrameAllocation(EntryCallLiveCount(entry, parameters), 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, landing);
            EmitEntryCall(entry);
            owner.Op(TryEnd, YRegisterTag, 0);
            normalResult();

            Mark(landing);
            owner.Op(TryCase, YRegisterTag, 0);
            if (kind is not null)
            {
                owner.Op(ExactEqualTest, LabelTag, propagate);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(kind);
            }

            if (filter is not null)
            {
                EmitColumnComparison(1, filter, propagate);
            }

            errorResult();
            if (propagate != 0)
            {
                Mark(propagate);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            }

            return true;
        }

        private Action? ReadProtectedValue(Expr expression, string? name, int register)
        {
            if (TryFoldSourceConstant(expression, out Term constant))
            {
                return () =>
                {
                    owner.EmitConstant(constant, 0);
                    owner.EmitFrameReturn(1);
                };
            }

            if (expression is Expr.Variable direct && direct.Name == name)
            {
                return () =>
                {
                    if (register != 0)
                    {
                        owner.MoveToX0(XRegisterTag, register);
                    }

                    owner.EmitFrameReturn(1);
                };
            }

            if (expression is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable payload] }
                && payload.Name == name)
            {
                return () =>
                {
                    EmitOwnedRecordHeap(3, register + 1);
                    EmitWrappingPair(wrapper, register);
                    owner.EmitFrameReturn(1);
                };
            }

            return null;
        }
    }
}
