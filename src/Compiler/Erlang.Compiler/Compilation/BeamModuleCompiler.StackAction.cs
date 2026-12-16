using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<int>? PlanStackAction(StackReduction plan, bool states, bool values)
        {
            if (plan.Result is null or Expr.Variable)
            {
                return PlanReturnedStackValue(plan, states, values);
            }

            if (PlanCheckedStackProjection(plan, states, values) is { } projected)
            {
                return projected;
            }

            if (PlanStackFieldProjection(plan, states, values) is { } projection)
            {
                return projection;
            }

            if (PlanStackArguments(plan, states, values) is { } invocation)
            {
                return invocation;
            }

            if (ReadExpandedStackBindings(plan) is { } expanded
                && PlanStackArguments(
                    expanded,
                    states,
                    values,
                    expanded: true
                ) is { } compact)
            {
                return compact;
            }

            if (PlanCheckedStackAction(plan, values) is { } check)
            {
                return check;
            }

            if (plan.Result is Expr.Sequence)
            {
                return PlanProjectedStackPair(plan, states, values);
            }

            plan = plan with { Result = ExpandStackRecords(plan.Result) };

            if (PlanStackCallGroup(plan, states, values) is { } group)
            {
                return group;
            }

            if (PlanStackPipeline(plan, states, values) is { } pipeline)
            {
                return pipeline;
            }

            int count = plan.Values.Length;
            if (count == 1 && (plan.Result is Expr.Call || plan.Result is Expr.Tuple { Items: [_, Expr.Call] }))
            {
                return PlanStackCalls(plan, states, values);
            }

            if (!TryFoldSourceConstant(plan.Result, out var constant))
            {
                return PlanStackConstruction(plan, states, values);
            }

            return failure =>
            {
                int tail = count == 1 ? 0 : 2;
                int input = 3;
                for (int i = 0; i < count; i++)
                {
                    if (i != 0 || !values)
                    {
                        owner.EmitNonemptyList(input, failure);
                    }

                    if (i + 1 == count)
                    {
                        EmitOwnedRecordHeap(ConsHeapWords, plan.Target.Arguments.Count);
                    }

                    owner.Op(GetTail, XRegisterTag, input);
                    owner.Operand(XRegisterTag, tail);
                    input = tail;
                }

                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(constant);
                owner.Operand(XRegisterTag, tail);
                owner.Operand(XRegisterTag, 3);
                var head = (Expr.Call)plan.Target.Arguments[0];
                if (count > 1)
                {
                    owner.EmitCallLine(head, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                }

                EmitStackHead(
                    head,
                    count == 1 ? 2 : 0,
                    states && count == 1,
                    count == 1
                );
                if (plan.Key is not null)
                {
                    owner.EmitConstant(plan.Key, 1);
                }

                EmitPreparedTail(plan.Target, location);
            };
        }

        private void EmitStackHead(
            Expr.Call head,
            int position,
            bool nonempty,
            bool line,
            int tag = XRegisterTag
        )
        {
            if (nonempty)
            {
                owner.Op(GetHead, tag, position);
            }
            else
            {
                if (line)
                {
                    owner.EmitCallLine(head, location);
                }

                owner.Op(BifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Hd, 1));
                owner.EmitTypedRegister(position, ProperListTypeBits, registerTag: tag);
            }

            owner.Operand(XRegisterTag, 0);
        }
    }
}
