using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<int>? PlanReturnedStackValue(StackReduction plan, bool states, bool values)
        {
            int count = plan.Values.Length;
            if (count == 0 || count > 1 && plan.Pop is null)
            {
                return null;
            }

            // A checked identity still has to visit every requested cell.
            // A returned last binding with the same tail is already a cons.
            int selected = -1;
            if (plan.Result is Expr.Variable value)
            {
                selected = Array.FindIndex(plan.Values, item => item.Name == value.Name && !IsWildcard(item));
                if (selected < 0)
                {
                    return null;
                }
            }
            else if (plan.Result is not null)
            {
                return null;
            }

            bool keep = selected < 0 || count == 1;
            bool suffix = selected == count - 1 && count > 1;
            int width = plan.Target.Arguments.Count;
            var head = (Expr.Call)plan.Target.Arguments[0];

            return mismatch =>
            {
                // X3 is the badmatch value until the last successful test.
                // X2 dies when the previous state stack moves into X0. Its
                // first user gets X2, and the other live value takes X[width].
                int input = 3;
                int retained = selected == 0 ? 2 : width;
                int cursor = selected == 0 && !keep ? width : 2;
                for (int index = 0; index < count; index++)
                {
                    if (index > 0 || !values)
                    {
                        owner.EmitNonemptyList(input, mismatch);
                    }

                    if (index + 1 == count)
                    {
                        if (keep)
                        {
                            break;
                        }

                        if (suffix)
                        {
                            owner.EmitCallLine(head, location);
                            owner.MoveRegister(
                                XRegisterTag,
                                input,
                                XRegisterTag,
                                3
                            );
                            break;
                        }

                        EmitOwnedRecordHeap(ConsHeapWords, width + 1);
                        int tail = retained == 2 ? 3 : 2;
                        owner.Op(GetTail, XRegisterTag, input);
                        owner.Operand(XRegisterTag, tail);
                        owner.Op(PutList, XRegisterTag, retained);
                        owner.Operand(XRegisterTag, tail);
                        owner.Operand(XRegisterTag, 3);
                        break;
                    }

                    if (index == selected)
                    {
                        owner.EmitListParts(
                            input,
                            XRegisterTag,
                            retained,
                            XRegisterTag,
                            cursor
                        );
                    }
                    else
                    {
                        owner.Op(GetTail, XRegisterTag, input);
                        owner.Operand(XRegisterTag, cursor);
                    }

                    input = cursor;
                }

                if (count > 1)
                {
                    if (!suffix)
                    {
                        owner.EmitCallLine(head, location);
                    }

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
                    count == 1 && states,
                    count == 1
                );
                if (plan.Key is not null)
                {
                    owner.EmitConstant(plan.Key, 1);
                }

                EmitPreparedTail(plan.Target, location);
            };
        }
    }
}
