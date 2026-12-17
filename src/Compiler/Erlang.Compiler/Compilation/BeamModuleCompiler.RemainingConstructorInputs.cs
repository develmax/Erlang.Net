using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // beam_trim resumes the liveness walk on the remapped suffix
    // after each successful trim. Outgoing tuple/list construction
    // can expose a further kill just before the last local consumer.
    private byte[]? TrimRemainingConstructorInputs(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        var sites = new HashSet<int>();
        int width = 0;
        for (int index = 0; index < body.Count; index++)
        {
            var op = body[index];
            if (op.Definition.Opcode == TrimFrame)
            {
                width = (int)op.Operands[1].Value;
            }
            else if (op.Definition.Opcode is not (LocalCall or ExternalCall or Line or Move or PutTuple
                or TestHeap or PutList or InitYRegisters))
            {
                width = 0;
            }

            if (width == 0 || op.Definition.Opcode != InitYRegisters)
            {
                continue;
            }

            int call = index + 1;
            while (call < body.Count && body[call].Definition.Opcode == Line)
            {
                call++;
            }

            if (call >= body.Count || body[call].Definition.Opcode != LocalCall)
            {
                continue;
            }

            var killed = op.Operands.Skip(1).ToHashSet();
            int start = index - 1;
            while (start >= 0 && body[start] is
                { Definition.Opcode: Move, Operands: [var source, { Kind: BeamOperandParameters.X }] })
            {
                killed.Remove(source);
                start--;
            }

            if (start < 0 || body[start].Definition.Opcode != PutList || killed.Count != 0)
            {
                continue;
            }

            // No new entry, handler, Y read, write or frame change
            // between the kill and the return. Let the existing solver
            // verify the suffix and compute the least-cost trim.
            int end = call + 1;
            while (end < body.Count && body[end].Definition.Opcode is (Line or Move or LocalCall or ExternalCall)
                && !body[end].Operands.Any(operand => operand.Kind == BeamOperandParameters.Y))
            {
                end++;
            }

            if (end + 1 < body.Count && body[end].Definition.Opcode == Deallocate
                && body[end].Operands[0].Value == width && body[end + 1].Definition.Opcode == Return)
            {
                sites.Add(op.Offset);
            }
        }

        return sites.Count == 0 ? null : TrimLinearStackFrames(code, labelCount, sites);
    }
}
