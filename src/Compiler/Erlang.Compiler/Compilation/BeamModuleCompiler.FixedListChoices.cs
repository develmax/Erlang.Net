using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private MappedListItem? ReadFixedListChoice(
            Expr expression,
            Erlang.Pattern.Variable[] reserved,
            Erlang.Pattern.Variable[] fields,
            Erlang.Pattern.Variable current
        )
        {
            if (ReadInlineValueChoice(expression, reserved, true) is not
                {
                    Input: Expr.Tuple tuple, Integer: var typed, Other: var remaining
                }
                || !MatchesVariables(
                    tuple.Items,
                    fields[0],
                    fields[1],
                    current
                )
                || !TryFoldSourceConstant(typed.Arguments[1], out var first)
                || !TryFoldSourceConstant(typed.Arguments[2], out var second)
                || !TryFoldSourceConstant(remaining.Arguments[1], out var low)
                || !TryFoldSourceConstant(remaining.Arguments[2], out var high))
            {
                return null;
            }

            return new MappedListItem(
                typed,
                first,
                second,
                new MappedListItem(remaining, low, high)
            );
        }

        private void EmitFixedListChoices(IReadOnlyList<MappedListItem> mapping, int retained, int frame)
        {
            int count = mapping.Count;
            EmitSavedTuplePart(
                retained,
                1,
                YRegisterTag,
                retained
            );
            for (int i = 0; i < count; i++)
            {
                int other = Label();
                bool last = i + 1 == count;
                int join = last ? 0 : Label();
                int input = i == 0 ? 1 : count - i;
                owner.Op(IsInteger, LabelTag, other);
                owner.Operand(i == 0 ? XRegisterTag : YRegisterTag, input);
                EmitChoice(mapping[i]);
                if (!last)
                {
                    owner.Op(Jump, LabelTag, join);
                }

                Mark(other);
                EmitChoice(mapping[i].Alternative!);
                if (!last)
                {
                    Mark(join);
                }

                void EmitChoice(MappedListItem item)
                {
                    owner.EmitConstant(item.Second, 2);
                    if (i == 0)
                    {
                        ReloadOutgoingY(retained, 3);
                        owner.MoveToX0(XRegisterTag, input);
                        owner.EmitConstant(item.First, 1);
                    }
                    else
                    {
                        owner.EmitConstant(item.First, 1);
                        ReloadOutgoingY(retained, 3);
                        ReloadOutgoingY(input, 0);
                        if (last)
                        {
                            owner.MoveRegister(
                                YRegisterTag,
                                0,
                                YRegisterTag,
                                retained
                            );
                            EmitRangeTrim(2, frame - 2);
                        }
                        else
                        {
                            owner.InitStackSlot(input);
                        }
                    }

                    EmitBranchCall(item.Call, default);
                    if (last)
                    {
                        EmitOwnedRecordHeap(count * ConsHeapWords, 1);
                        EmitFormatCons(
                            XRegisterTag,
                            0,
                            null,
                            0,
                            0
                        );
                        for (int slot = 0; slot < frame - 2; slot++)
                        {
                            EmitFormatCons(
                                YRegisterTag,
                                slot,
                                XRegisterTag,
                                0,
                                0
                            );
                        }

                        owner.EmitFrameReturn(frame - 2);
                    }
                    else
                    {
                        SaveOutgoingX(0, i == 0 ? 0 : input);
                    }
                }
            }
        }
    }
}
