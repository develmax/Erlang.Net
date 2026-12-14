using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Reduce a value stack by one projection and a chain of tuple constructors.
        // Read only from matched heads, preserving the original list for badmatch.
        private Action<int>? PlanStackCallGroup(StackReduction plan, bool states, bool values)
        {
            if (plan.Result is not { } result || plan.Target.Arguments.Count != ReductionArgumentCount
                || plan.Key is not null || result is not (Expr.Call or Expr.Tuple))
            {
                return null;
            }

            int count = plan.Values.Length;
            int last = count - 1;
            int words = ConsHeapWords;
            int argument = -1;
            Expr.Call? project = null;
            int[] saved = new int[count];
            int[] source = new int[count];
            List<Action> constructors = [];
            if (ReadMember(result) is null || project is not { } call
                || saved[argument] != 0 || saved[last] != 0)
            {
                return null;
            }

            // Number surviving values in reverse extraction order, below the state cursor.
            int state = 1;
            for (int i = last - 1; i >= 0; i--)
            {
                if (saved[i] != 0)
                {
                    saved[i] = state++;
                }
            }

            return failure =>
            {
                int input = 3;
                int live = ReductionArgumentCount;
                for (int i = 0; i < last; i++)
                {
                    if (i > 0 || !values)
                    {
                        owner.EmitNonemptyList(input, failure);
                    }

                    int next = input;
                    if (i == 0)
                    {
                        next = saved[i] != 0 || i == argument ? live++ : 2;
                    }

                    if (saved[i] != 0 || i == argument)
                    {
                        source[i] = i == 0 ? 2 : live++;
                        owner.EmitListParts(
                            input,
                            XRegisterTag,
                            source[i],
                            XRegisterTag,
                            next
                        );
                    }
                    else
                    {
                        owner.Op(GetTail, XRegisterTag, input);
                        owner.Operand(XRegisterTag, next);
                    }

                    input = next;
                }

                if (last > 0 || !values)
                {
                    owner.EmitNonemptyList(input, failure);
                }

                int frame = state + 5;
                EmitFrameAllocation(live, frame);
                for (int i = last - 1; i >= 0; i--)
                {
                    if (saved[i] != 0)
                    {
                        SaveOutgoingX(source[i], saved[i]);
                    }
                }

                int cursor = last == 0 ? frame - 2 : state;
                if (last != 0)
                {
                    SaveOutgoingX(0, cursor);
                }

                int first = last == 0 ? state : state + 1;
                int slot = first;
                for (int x = ReductionArgumentCount - 1; x > 0; x--)
                {
                    if (x != 3 && (x != 2 || last == 0))
                    {
                        SaveOutgoingX(x, slot++);
                    }
                }

                if (argument == last)
                {
                    owner.EmitListParts(
                        input,
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                }
                else
                {
                    owner.Op(GetTail, XRegisterTag, input);
                    owner.Operand(YRegisterTag, 0);
                    owner.MoveToX0(XRegisterTag, source[argument]);
                }

                EmitBranchCall(call, location);
                EmitOwnedRecordHeap(words, 1);
                foreach (var construct in constructors)
                {
                    construct();
                }

                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitStackHead(
                    (Expr.Call)plan.Target.Arguments[0],
                    cursor,
                    last == 0 && states,
                    true,
                    YRegisterTag
                );
                if (last != 0)
                {
                    ReloadOutgoingY(cursor, 2);
                }

                slot = first;
                for (int x = ReductionArgumentCount - 1; x > 0; x--)
                {
                    if (x != 3 && (x != 2 || last == 0))
                    {
                        ReloadOutgoingY(slot++, x);
                    }
                }

                EmitProtectedProjectionTail(plan.Target, frame, location);
            };

            Action? ReadMember(Expr item)
            {
                if (item is Expr.Call operation)
                {
                    if (project is not null || operation.Arguments is not [Expr.Variable variable]
                        || !BindActionCall(ref operation)
                        || operation.Module is null && !HasOrdinaryClosedTryTarget(operation))
                    {
                        return null;
                    }

                    argument = Array.FindIndex(plan.Values, entry => entry.Name == variable.Name);
                    if (argument < 0)
                    {
                        return null;
                    }

                    project = operation;

                    return () => owner.Operand(XRegisterTag, 0);
                }

                if (item is Expr.Variable value)
                {
                    int index = Array.FindIndex(plan.Values, entry => entry.Name == value.Name);
                    if (index < 0)
                    {
                        return null;
                    }

                    saved[index] = -1;

                    return () => owner.Operand(YRegisterTag, saved[index]);
                }

                if (TryFoldSourceConstant(item, out var literal))
                {
                    return () => owner.LiteralOperand(literal);
                }

                // Only the enclosing constructor chain may consume X0.
                // A second independent tuple would require another live register.
                if (item is not Expr.Tuple tuple || project is not null)
                {
                    return null;
                }

                List<Action> fields = [];
                foreach (var field in tuple.Items)
                {
                    if (ReadMember(field) is not { } emit)
                    {
                        return null;
                    }

                    fields.Add(emit);
                }

                if (project is null)
                {
                    return null;
                }

                words += fields.Count + 1;
                constructors.Add(() =>
                {
                    owner.EmitTupleHeader(XRegisterTag, fields.Count);
                    foreach (var emit in fields)
                    {
                        emit();
                    }
                });

                return () => owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
