using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<int>? PlanStackCalls(StackReduction plan, bool states, bool values)
        {
            var item = plan.Values[0];
            Expr.Call? prepare = null;
            Expr.Call project;
            Atom? tag = null;
            switch (plan.Result)
            {
                case Expr.Call call:
                    project = call;
                    break;
                case Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.Call second] }:
                    tag = key;
                    project = second;
                    break;
                case Expr.Tuple { Items: [Expr.Call first, Expr.Call last] } when MatchesVariables(first.Arguments, item)
                    && HasOrdinaryClosedTryTarget(first):
                    prepare = first;
                    project = last;
                    break;
                default:
                    return null;
            }

            if (!HasOrdinaryClosedTryTarget(project) || !MatchesVariables(project.Arguments, item))
            {
                return null;
            }

            return failure =>
            {
                if (!values)
                {
                    owner.EmitNonemptyList(3, failure);
                }

                int size = plan.Target.Arguments.Count;
                int frame = prepare is null ? size - 1 : size;
                EmitFrameAllocation(size, frame);
                int slot = frame - 5;
                for (int x = size - 1; x > 0; x--)
                {
                    if (x != 3)
                    {
                        SaveOutgoingX(x, slot++);
                    }
                }

                owner.EmitListParts(
                    3,
                    prepare is null ? XRegisterTag : YRegisterTag,
                    prepare is null ? 0 : 1,
                    YRegisterTag,
                    0
                );
                var at = location;
                if (prepare is not null)
                {
                    ReloadOutgoingY(1, 0);
                    at = EmitBranchCall(prepare, at);
                    owner.Op(Swap, YRegisterTag, 1);
                    owner.Operand(XRegisterTag, 0);
                }

                EmitBranchCall(project, at);
                bool pair = prepare is not null || tag is not null;
                EmitOwnedRecordHeap(ConsHeapWords + (pair ? 3 : 0), 1);
                if (pair)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    if (tag is not null)
                    {
                        owner.LiteralOperand(tag);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, 1);
                    }

                    owner.Operand(XRegisterTag, 0);
                }

                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitStackHead(
                    (Expr.Call)plan.Target.Arguments[0],
                    frame - 2,
                    states,
                    true,
                    YRegisterTag
                );
                slot = frame - 5;
                for (int x = size - 1; x > 0; x--)
                {
                    if (x != 3)
                    {
                        ReloadOutgoingY(slot++, x);
                    }
                }

                if (plan.Key is not null)
                {
                    owner.EmitConstant(plan.Key, 1);
                }

                EmitProtectedProjectionTail(plan.Target, frame, location);
            };
        }
    }
}
