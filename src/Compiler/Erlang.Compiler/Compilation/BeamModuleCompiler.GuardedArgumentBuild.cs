using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Consume constructor inputs before scheduling the parallel move to
        // call registers. A field's last read permits reusing the register,
        // including X0 when it forms a cycle with a forwarded argument.
        private bool TryEmitGuardedArgumentBuild(FunctionDefinition function, int failure)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [{ Guard: { } test } clause]
                || !HasUnconditionalParameters(clause)
                || ReadEntryTypeGuard(clause, test) is not { } guard)
            {
                return false;
            }

            Expr.Call call;
            Term? result = null;
            if (clause.Body is Expr.Sequence { Items: [Expr.Call effect, Expr.Literal literal] })
            {
                call = effect;
                result = literal.Value;
            }
            else if (clause.Body is Expr.Call tail)
            {
                call = tail;
            }
            else
            {
                return false;
            }

            if (!BindActionCall(ref call) || !call.Arguments.Any(item => item is Expr.Tuple or Expr.List))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Erlang.Pattern.Variable>().Select((variable, index) => (variable.Name, index))
                .Where(item => item.Name != VariableScopeNames.Wildcard).ToDictionary(item => item.Name, item => item.index);
            if (ReadCallArgumentConstructions(
                call.Arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: inputs,
                stageConsOperands: true,
                isSelf: IsReceiverSelf
            ) is not { } plan
                || plan.SelfRegister is null && !plan.Moves.Any(move =>
                    plan.Moves.Any(other => other.Source == move.Destination && other.Destination == move.Source)))
            {
                return false;
            }

            EmitProjectionTest(guard.Opcode, guard.Register, failure);
            if (result is null)
            {
                EmitCallArgumentConstructions(plan, -1);
                EmitPreparedTail(call, location);
            }
            else
            {
                EmitFrameAllocation(plan.Live, 0, plan.Constructions.Sum(item => item.HeapWords));
                EmitCallArgumentConstructions(plan, -1, heapChecked: true);
                EmitBranchCall(call, location);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn(0);
            }

            return true;
        }
    }
}
