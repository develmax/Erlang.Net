using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ScheduleDeclaredNativeFrameEntry(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !code.Span.Contains(NifStart)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 2; index + 2 < body.Count; index++)
        {
            if (body[index].Definition.Opcode != NifStart
                || body[index - 1].Definition.Opcode != Label
                || body[index - 2] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, var arity] }
                || body[index + 1].Definition.Opcode is not (Allocate or AllocateHeap or TestHeap))
            {
                continue;
            }

            int end = index + 2;
            if (body[index + 1].Definition.Opcode != TestHeap)
            {
                while (end + 1 < body.Count && body[end] is
                    {
                        Definition.Opcode: Move, Operands: [
                        { Kind: BeamOperandParameters.X } argument,
                        { Kind: BeamOperandParameters.Y }]
                    } && argument.Value < arity.Value)
                {
                    end++;
                }
            }

            // The pre-codegen frame allocation and entry copy precede the
            // first Core instruction. The native marker still owns this entry.
            int marker = body[index].Offset;
            int allocation = body[index + 1].Offset;
            int next = body[end].Offset;
            output.Write(code.Span[copied..marker]);
            output.Write(code.Span[allocation..next]);
            output.Write(code.Span[marker..allocation]);
            copied = next;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }
}
