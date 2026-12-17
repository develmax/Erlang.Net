using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAppendedLength(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity == 0 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [{ Guard: null, Body: Expr.Call { Arguments: [.., Expr.Call length] } tail } clause]
                || !HasUnconditionalParameters(clause) || clause.Patterns.Any(item => item is not Erlang.Pattern.Variable)
                || !HasOrdinaryClosedTryTarget(tail) || tail.Arguments.Count != function.Arity + 1
                || !MatchesVariables(tail.Arguments.Take(function.Arity).ToArray(), clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || length.Arguments is not [Expr.Variable argument] || !IsDirectStateBif(length, AutoImportNames.Length, argument.Name))
            {
                return false;
            }

            int register = Array.FindIndex(clause.Patterns.ToArray(), item =>
                item is Erlang.Pattern.Variable input && input.Name == argument.Name);
            if (register < 0 || !owner.HasNonemptyListEntryFact((function.Name, function.Arity), register))
            {
                return false;
            }

            // GC retains all forwarded inputs. The length result extends
            // the live X prefix without destroying the original list.
            owner.EmitCallLine(length, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.EmitTypedRegister(register, ConsTypeBits);
            owner.Operand(XRegisterTag, function.Arity);
            EmitPreparedTail(tail, CallLocation(length, location));

            return true;
        }

        // Multiple clauses may share the order of the transforms but have
        // different guards and targets. Do not hoist even a common first call
        // above the guard. Its effects belong to the selected clause.
        private bool TryEmitGuardedTransformPairs(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 2)
            {
                return false;
            }

            var plans = new List<(byte Test, Expr.Call First, Expr.Call? Second, Expr.Call Tail)>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                        Body: Expr.Call { Arguments: [Expr.Call first, var right] } tail
                    }
                    || !DistinctBindings(a, b) || !MatchesVariables(first.Arguments, a)
                    || !TryResolveOrdinaryCallTarget(first, out var fm) || !TryResolveOrdinaryCallTarget(tail, out var tm))
                {
                    return false;
                }

                Expr.Call? second = null;
                if (right is Expr.Call transform && MatchesVariables(transform.Arguments, b)
                    && TryResolveOrdinaryCallTarget(transform, out var sm))
                {
                    second = transform with { Module = sm };
                }
                else if (right is not Expr.Variable v || v.Name != b.Name)
                {
                    return false;
                }

                byte test;
                if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsAtom, b))
                {
                    test = IsAtom;
                }
                else if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsList, b))
                {
                    test = IsList;
                }
                else
                {
                    return false;
                }

                if (plans.Any(plan => plan.Test == test))
                {
                    return false;
                }

                plans.Add((test, first with { Module = fm }, second, tail with { Module = tm }));
            }

            for (int index = 0; index < plans.Count; index++)
            {
                var plan = plans[index];
                int next = index + 1 == plans.Count ? failure : Label();
                EmitProjectionTest(plan.Test, 1, next);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                var at = EmitBranchCall(plan.First, location);
                if (plan.Second is not null)
                {
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    at = EmitBranchCall(plan.Second, at);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                }
                else
                {
                    ReloadOutgoingY(0, 1);
                }

                EmitProtectedProjectionTail(plan.Tail, 1, at);
                if (index + 1 < plans.Count)
                {
                    Mark(next);
                }
            }

            return true;
        }

        // Preserve both inputs until the dynamic callback has returned.
        // The nil arm discards the result, the other arm forwards it to a
        // tail call. The list must be constructed after the apply in either arm.
        private bool TryEmitDynamicConsCase(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable state],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable module, Expr.Literal { Value: Atom member }, var args] } read,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.List { Items: [], Tail: null } or Erlang.Pattern.Literal { Value: Nil }], Body: var direct },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable found],
                                Body: Expr.Call { Arguments: [Expr.Variable first, var nested] } tail
                            }]
                        }
                    }]
                || !DistinctBindings(receiver, state, found) || !IsExpandedApply(read)
                || !TryFoldSourceConstant(args, out var list) || list is not Nil
                || module.Name != receiver.Name || first.Name != found.Name
                || !IsCons(direct, receiver.Name, state.Name) || !IsCons(nested, receiver.Name, state.Name)
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            int nonempty = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(member, 1);
            owner.EmitCallLine(read, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
            EmitProjectionTest(IsNil, 0, nonempty);
            Cons(0);
            owner.EmitFrameReturn(2);
            Mark(nonempty);
            Cons(1);
            EmitProtectedProjectionTail(tail with { Module = target }, 2, CallLocation(read, location));

            return true;

            static bool IsCons(Expr value, string head, string rest) =>
                value is Expr.List { Items: [Expr.Variable h], Tail: Expr.Variable t }
                    && h.Name == head && t.Name == rest;

            void Cons(int destination)
            {
                EmitOwnedRecordHeap(ConsHeapWords, destination);
                owner.Op(PutList, YRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, destination);
            }
        }
    }
}
