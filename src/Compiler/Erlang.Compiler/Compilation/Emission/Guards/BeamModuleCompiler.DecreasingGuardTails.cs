using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Share a prefix of pure tests across clauses in their original order.
        // On failure, the longest shorter prefix already proved wins.
        private bool TryEmitDecreasingGuardTails(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses.Count < 2 || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            var tests = new List<(byte Opcode, int Register)>();
            var plans = new List<(int Length, EntryCall Target)>();
            foreach (var clause in function.Clauses)
            {
                if (!HasUnconditionalParameters(clause) || clause.Body is not Expr.Call call
                    || ReadEntryCall(call, clause.Patterns.Cast<Erlang.Pattern.Variable>().Select(item => item.Name).ToArray()) is not { } target)
                {
                    return false;
                }

                int count = 0;
                if (clause.Guard is { } guard && !Read(guard))
                {
                    return false;
                }
                if (plans.Count > 0 && count >= plans[^1].Length)
                {
                    return false;
                }
                plans.Add((count, target));

                bool Read(Expr condition)
                {
                    if (condition is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                    {
                        return Read(both.Left) && Read(both.Right);
                    }
                    if (ReadEntryTypeGuard(clause, condition) is not { } test)
                    {
                        return false;
                    }
                    if (plans.Count == 0)
                    {
                        tests.Add(test);
                    }

                    return count < tests.Count && tests[count++] == test;
                }
            }

            if (tests.Count < 2)
            {
                return false;
            }

            int[] labels = plans.Skip(1).Select(_ => Label()).ToArray();
            int row = plans.Count - 1;
            for (int i = 0; i < tests.Count; i++)
            {
                while (row > 0 && plans[row - 1].Length <= i)
                {
                    row--;
                }

                int fail = plans[row].Length <= i ? labels[row - 1] : failure;
                owner.Op(tests[i].Opcode, LabelTag, fail);
                owner.Operand(XRegisterTag, tests[i].Register);
            }
            for (int i = 0; i < plans.Count; i++)
            {
                if (i != 0)
                {
                    Mark(labels[i - 1]);
                }
                EmitRegisterTailCall(plans[i].Target);
            }

            return true;
        }

        private bool TryEmitProtectedInsertedArgument(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity == 0 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call { Arguments.Count: 0 } prepare },
                        Expr.Try
                        {
                            Body: Expr.Call invoke, Clauses: [], After: null, Catches: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Literal { Value: Atom reason }, var trace
                            ]
                                    }], Body: Expr.Literal recovered
                                }
                        ]
                        }
                    ]
                    }
                } clause] || !HasUnconditionalParameters(clause) || !IsWildcard(trace)
                || !TryResolveOrdinaryCallTarget(prepare, out var first)
                || !TryResolveOrdinaryCallTarget(invoke, out var last))
            {
                return false;
            }

            var arguments = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToList();
            int position = Array.FindIndex(invoke.Arguments.ToArray(), item => item is Expr.Variable arg && arg.Name == name.Name);
            if (position < 0 || position > function.Arity)
            {
                return false;
            }
            arguments.Insert(position, name);
            if (!DistinctBindings(arguments.ToArray()) || !MatchesVariables(invoke.Arguments, arguments.ToArray()))
            {
                return false;
            }

            int arity = function.Arity;
            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(arity, arity + 1);
            EmitFrameInitialization(arity, arity + 1);
            for (int i = arity - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, arity - 1 - i);
            }
            var at = EmitBranchCall(prepare with { Module = first }, location);
            owner.Op(TryEnter, YRegisterTag, arity);
            owner.Operand(LabelTag, handler);
            int upper = position == 0 ? arity : arity - 1;
            for (int i = upper; i > position; i--)
            {
                ReloadOutgoingY(arity - i, i);
            }
            if (position > 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    position
                );
                if (position < arity)
                {
                    ReloadOutgoingY(0, arity);
                }
                for (int i = position - 1; i >= 0; i--)
                {
                    ReloadOutgoingY(arity - 1 - i, i);
                }
            }
            ClearDetailSlots(Enumerable.Range(0, arity).ToArray());
            EmitBranchCall(invoke with { Module = last }, at);
            owner.Op(TryEnd, YRegisterTag, arity);
            owner.EmitFrameReturn(arity + 1);
            EmitMatchedExceptionClass(
                handler,
                arity,
                kind,
                propagate
            );
            owner.EmitAtomTest(1, reason.Name, propagate);
            owner.EmitConstant(recovered.Value, 0);
            owner.EmitFrameReturn(arity + 1);
            EmitUncaughtException(propagate);

            return true;
        }
    }
}
