using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? SeparateCheckedWaitFrame(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(IsPid)
            || !code.Span.Contains(WaitTimeout)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, operands) = decoded;
        using var output = new MemoryStream(code.Length);
        int copied = 0;
        int entry = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int start = entry;
            entry = end + 1;
            (int[] Owners, Dictionary<int, bool[]> Uses)? ownership = null;
            for (int check = start + 1; check + 6 < end; check++)
            {
                if (ReadCheckedWaitBranch(body, check, end) is not { } branch)
                {
                    continue;
                }

                ownership ??= ReadDisjointFrameOwnership(body, start, end);
                if (ownership is not { } frame)
                {
                    break;
                }

                int allocation = frame.Owners[check - start];
                if (allocation < start || frame.Owners[branch.Wait - start] != allocation
                    || body[allocation] is not { Definition.Opcode: Allocate, Operands: [{ Value.IsOne: true }, var live] }
                    || !frame.Uses[allocation][0])
                {
                    continue;
                }

                // The old value is live on the timeout arm. Give it its own
                // home across the test, then trim that home on success.
                EmitFrame(
                    allocation,
                    check,
                    branch.Release,
                    end,
                    frame.Owners,
                    start,
                    (int)live.Value
                );
                break;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void EmitFrame(
            int allocation,
            int check,
            int acceptedRelease,
            int end,
            int[] owners,
            int start,
            int live
        )
        {
            int first = body[allocation].Offset;
            output.Write(code.Span[copied..first]);
            output.WriteByte(Allocate);
            Unsigned(2);
            Unsigned(live);
            WriteFrameInitialization(output, [0]);
            copied = body[allocation + 1].Offset;
            int operand = FirstStackOperandAtOrAfter(operands, copied);

            for (int index = allocation + 1; index < end; index++)
            {
                if (owners[index - start] != allocation || (index > check + 1 && index <= acceptedRelease))
                {
                    continue;
                }

                BeamInstruction instruction = body[index];
                int next = body[index + 1].Offset;
                if (index == check)
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    output.WriteByte(Move);
                    BeamCompactWriter.Write(output, XRegisterTag, 0);
                    BeamCompactWriter.Write(output, YRegisterTag, 0);
                    copied = instruction.Offset;
                }
                else if (index == check + 1)
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    output.WriteByte(Move);
                    BeamCompactWriter.Write(output, YRegisterTag, 0);
                    BeamCompactWriter.Write(output, YRegisterTag, 1);
                    output.WriteByte(TrimFrame);
                    Unsigned(1);
                    Unsigned(1);
                    copied = next;
                    continue;
                }
                else if (LinearFrameSizeOperand(instruction.Definition.Opcode) is int size && size >= 0)
                {
                    int from = instruction.Offset + 1;
                    var cursor = new BeamCursor(code[from..]);
                    for (int position = 0; position < size; position++)
                    {
                        _ = BeamCompactReader.Read(cursor);
                    }
                    output.Write(code.Span[copied..(from + cursor.Position)]);
                    Unsigned(2);
                    _ = BeamCompactReader.Read(cursor);
                    copied = from + cursor.Position;
                }

                while (operand < operands.Count && operands[operand].Start < instruction.Offset)
                {
                    operand++;
                }
                while (operand < operands.Count && operands[operand].Start < next)
                {
                    var (from, to, _) = operands[operand++];
                    output.Write(code.Span[copied..from]);
                    BeamCompactWriter.Write(output, YRegisterTag, 1);
                    copied = to;
                }
            }
        }

        void Unsigned(int value) => BeamCompactWriter.Write(output, BeamWire.UnsignedTag, value);
    }

    private static (int Release, int Wait)? ReadCheckedWaitBranch(IReadOnlyList<BeamInstruction> body, int check, int end)
    {
        if (body[check - 1].Definition.Opcode is not (LocalCall or ExternalCall)
            || body[check] is not
            {
                Definition.Opcode: IsPid,
                Operands: [var failed, { Kind: BeamOperandParameters.X, Value.IsZero: true }]
            }
            || !IsTrimRegisterMove(
                body[check + 1],
                BeamOperandParameters.X,
                0,
                BeamOperandParameters.Y,
                0
            ))
        {
            return null;
        }

        int release = check + 2;
        while (release < end && body[release].Definition.Opcode is
            (Move or Line or LocalCall or ExternalCall or TestHeap or PutTuple or PutList or GetTupleElement))
        {
            release++;
        }

        if (release + 4 >= end || body[release].Definition.Opcode != Deallocate
            || body[release + 1].Definition.Opcode != Return
            || body[release + 2] is not { Definition.Opcode: Label, Operands: [var wait] }
            || wait.Value != failed.Value
            || body[release + 3] is not { Definition.Opcode: WaitTimeout, Operands: [var restart, _] }
            || restart.Value != wait.Value || body[release + 4].Definition.Opcode != ReceiveTimeout)
        {
            return null;
        }

        for (int retry = release + 5; retry < end && body[retry].Definition.Opcode != Label; retry++)
        {
            BeamInstruction instruction = body[retry];
            int write = StackWriteOperand(instruction);
            for (int position = 0; position < instruction.Operands.Count; position++)
            {
                if (instruction.Operands[position].Kind == BeamOperandParameters.Y)
                {
                    return position != write ? (release, release + 3) : null;
                }
            }
            if (EndsBeamBlock(instruction.Definition.Opcode))
            {
                break;
            }
        }

        return null;
    }
}
