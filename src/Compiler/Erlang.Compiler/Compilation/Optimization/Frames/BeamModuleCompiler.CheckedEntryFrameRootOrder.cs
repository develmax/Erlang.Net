using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // All operands of the final tuple are live simultaneously. The
    // first definitions determine the allocation order, independently
    // of whether the source used tuple syntax or record syntax.
    private static IEnumerable<(int Allocation, int End, int Width)> ReadTupleRootIntervals(
        IReadOnlyList<BeamInstruction> body
    )
    {
        foreach (var plan in ReadCheckedEntryCallSchedules(body))
        {
            if (HasLinearRootDefinitions(body, plan))
            {
                yield return (plan.Allocation, plan.End, plan.Width);
            }
        }

        for (int index = 2; index + 4 < body.Count; index++)
        {
            if (body[index - 2].Definition.Opcode != FunctionInfo || body[index - 1].Definition.Opcode != Label
                || body[index] is not { Definition.Opcode: Allocate, Operands: [var width, _] }
                || width.Value < 2 || width.Value > BeamOperandParameters.MaximumRegister)
            {
                continue;
            }

            int end = index + 1;
            int definitions = 0;
            while (end < body.Count)
            {
                var item = body[end];
                if (item is { Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.X }, { Kind: BeamOperandParameters.Y }] })
                {
                    definitions++;
                }
                else if (item.Definition.Opcode is not (Line or InitYRegisters or LocalCall or ExternalCall))
                {
                    break;
                }

                end++;
            }

            if (end + 2 >= body.Count || definitions != width.Value || body[end].Definition.Opcode != TestHeap
                || body[end + 1] is not { Definition.Opcode: PutTuple, Operands: [var target, ..] } tuple
                || !IsBareX0(target) || body[end + 2].Definition.Opcode is not (Deallocate or TailLocalCallWithFrame or TailExternalCallWithFrame)
                || body[end + 2].Operands[^1] != width
                || tuple.Operands.Where(op => op.Kind == BeamOperandParameters.Y).Select(op => op.Value).Distinct().Count() != definitions)
            {
                continue;
            }

            yield return (index, end + 2, definitions);
        }
    }

    private byte[]? OrderCheckedEntryFrameRoots(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(IsTaggedTuple) && !code.Span.Contains(PutTuple)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, operands) = decoded;
        using var output = new MemoryStream();
        int copied = 0;
        int operand = 0;
        foreach (var schedule in ReadTupleRootIntervals(body).OrderBy(item => item.Allocation))
        {
            if (ReadFrameRootOrder(
                body,
                schedule.Allocation + 1,
                schedule.End,
                schedule.Width
            ) is not { } slots)
            {
                continue;
            }

            // Incoming arguments are defined in X order. Their independent
            // save moves can already have been scheduled in reverse order.
            // Keep subsequent call results in their evaluation order.
            var inputs = new List<(int Register, int Slot)>();
            for (int i = schedule.Allocation + 1; i < schedule.End; i++)
            {
                if (body[i].Definition.Opcode is Line or InitYRegisters)
                {
                    continue;
                }

                if (body[i] is not
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.X } input, { Kind: BeamOperandParameters.Y } saved]
                    })
                {
                    break;
                }

                inputs.Add(((int)input.Value, (int)saved.Value));
            }

            if (inputs.Count > 1)
            {
                int next = schedule.Width;
                foreach (var input in inputs.OrderBy(item => item.Register))
                {
                    slots[input.Slot] = --next;
                }
            }

            if (slots.Select((slot, index) => slot == index).All(same => same))
            {
                continue;
            }

            int start = body[schedule.Allocation + 1].Offset;
            while (operand < operands.Count && operands[operand].Start < start)
            {
                operand++;
            }

            for (int index = schedule.Allocation + 1; index < schedule.End; index++)
            {
                var instruction = body[index];
                int next = body[index + 1].Offset;
                if (instruction.Definition.Opcode == InitYRegisters)
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    WriteFrameInitialization(output, instruction.Operands.Skip(1)
                        .Select(item => slots[(int)item.Value]).Order().ToArray());
                    copied = next;
                    while (operand < operands.Count && operands[operand].Start < next)
                    {
                        operand++;
                    }

                    continue;
                }

                while (operand < operands.Count && operands[operand].Start < next)
                {
                    var (from, to, slot) = operands[operand++];
                    output.Write(code.Span[copied..from]);
                    BeamCompactWriter.Write(output, YRegisterTag, slots[slot]);
                    copied = to;
                }
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static bool HasLinearRootDefinitions(
        IReadOnlyList<BeamInstruction> body,
        CheckedEntryCallSchedule schedule
    )
    {
        var roots = new HashSet<int>();
        for (int index = schedule.Allocation + 1; index < schedule.End; index++)
        {
            var instruction = body[index];
            if (instruction.Definition.Opcode is not
                (Line or InitYRegisters or Move or GetTupleElement or LocalCall or ExternalCall))
            {
                return false;
            }

            int destination = StackAllocationDestination(instruction);
            if (destination < 0 || instruction.Operands[destination] is not { Kind: BeamOperandParameters.Y } slot
                || !roots.Add((int)slot.Value))
            {
                continue;
            }

            if (instruction.Definition.Opcode != Move || !IsBareX0(instruction.Operands[0])
                || roots.Count > 1 && body[index - 1].Definition.Opcode is not (LocalCall or ExternalCall))
            {
                return false;
            }

            if (roots.Count == schedule.Width)
            {
                return true;
            }
        }

        return false;
    }
}
