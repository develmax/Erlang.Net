using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // beam_ssa_codegen:prefer_xregs tracks copies until the source is
    // overwritten. These are already scheduled moves, so only forward
    // the source at its actual use. Do not change the parallel copy order.
    private static byte[]? PreferEntryArgumentRegisters(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body
    )
    {
        using var output = new MemoryStream();
        var copies = new Dictionary<int, BeamOperand>();
        int copied = 0;
        for (int frame = 0; frame < body.Count; frame++)
        {
            if (body[frame].Definition.Opcode is not (Allocate or AllocateHeap))
            {
                continue;
            }

            copies.Clear();
            for (int index = frame + 1; index + 1 < body.Count; index++)
            {
                var op = body[index];
                if (op.Definition.Opcode == Line)
                {
                    continue;
                }

                if (op.Definition.Opcode is InitYRegisters or TryEnter or CatchEnter)
                {
                    foreach (var slot in op.Operands)
                    {
                        if (slot.Kind == BeamOperandParameters.Y)
                        {
                            copies.Remove((int)slot.Value);
                        }
                    }

                    continue;
                }

                // Stop at joins, calls, heap checks and unmodelled writes.
                if (op is not
                    {
                        Definition.Opcode: Move, Operands: [
                        { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } source,
                        { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } destination]
                    })
                {
                    break;
                }

                if (destination.Kind == BeamOperandParameters.Y)
                {
                    if (source.Kind == BeamOperandParameters.X)
                    {
                        copies[(int)destination.Value] = source;
                    }
                    else
                    {
                        copies.Remove((int)destination.Value);
                    }

                    continue;
                }

                if (source.Kind == BeamOperandParameters.Y
                    && copies.TryGetValue((int)source.Value, out var original)
                    && !SameProjectionRegister(original, destination))
                {
                    output.Write(code.Span[copied..op.Offset]);
                    output.WriteByte(Move);
                    WriteRegister(output, original);
                    WriteRegister(output, destination);
                    copied = body[index + 1].Offset;
                }

                foreach (var (slot, value) in copies)
                {
                    if (SameProjectionRegister(value, destination))
                    {
                        copies.Remove(slot);
                    }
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

    private static byte[]? RemoveProtectedEntryArgumentReloads(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body
    )
    {
        using var output = new MemoryStream();
        int copied = 0;
        for (int info = 0; info + 3 < body.Count; info++)
        {
            if (body[info].Definition.Opcode != FunctionInfo
                || body[info + 1].Definition.Opcode != Label
                || body[info + 2].Definition.Opcode is not (Allocate or AllocateHeap))
            {
                continue;
            }

            var copies = new Dictionary<int, BeamOperand>();
            int index = info + 3;
            while (index < body.Count)
            {
                BeamInstruction instruction = body[index];
                if (instruction is
                    {
                        Definition.Opcode: Move,
                        Operands: [
                        { Kind: BeamOperandParameters.X, TypeIndex: null } source,
                        { Kind: BeamOperandParameters.Y, TypeIndex: null } saved
                        ]
                    })
                {
                    copies[(int)saved.Value] = source;
                }
                else if (instruction.Definition.Opcode == InitYRegisters)
                {
                    foreach (BeamOperand slot in instruction.Operands.Where(slot => slot.Kind == BeamOperandParameters.Y))
                    {
                        copies.Remove((int)slot.Value);
                    }
                }
                else if (instruction.Definition.Opcode != Line)
                {
                    break;
                }

                index++;
            }

            // Before the first call, a saved X value remains available
            // through a projection unless the projection overwrites it.
            if (index + 2 < body.Count && body[index] is
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } tuple,
                        var field,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } destination]
                }
                && body[index + 1] is
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } input,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } argumentRegister]
                }
                && copies.TryGetValue((int)tuple.Value, out var originalTuple)
                && copies.TryGetValue((int)input.Value, out var originalInput)
                && originalInput != destination)
            {
                output.Write(code.Span[copied..body[index].Offset]);
                output.WriteByte(GetTupleElement);
                WriteRegister(output, originalTuple);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, field.Value);
                WriteRegister(output, destination);
                if (originalInput != argumentRegister)
                {
                    output.WriteByte(Move);
                    WriteRegister(output, originalInput);
                    WriteRegister(output, argumentRegister);
                }

                copied = body[index + 2].Offset;
                continue;
            }

            if (copies.Count == 0 || index >= body.Count || body[index] is not
                {
                    Definition.Opcode: TryEnter or CatchEnter,
                    Operands: [{ Kind: BeamOperandParameters.Y } tag, _]
                })
            {
                continue;
            }

            // Installing the handler replaces its tag slot. The other Y copies
            // and the original argument registers survive the instruction.
            copies.Remove((int)tag.Value);
            for (int reload = index + 1; reload + 1 < body.Count; reload++)
            {
                BeamInstruction instruction = body[reload];
                if (instruction.Definition.Opcode == Line)
                {
                    continue;
                }

                if (instruction is not
                    {
                        Definition.Opcode: Move,
                        Operands: [
                        { Kind: BeamOperandParameters.Y, TypeIndex: null } saved,
                        { Kind: BeamOperandParameters.X, TypeIndex: null } argument
                        ]
                    }
                    || !copies.TryGetValue((int)saved.Value, out var original)
                    || original != argument)
                {
                    break;
                }

                output.Write(code.Span[copied..instruction.Offset]);
                copied = body[reload + 1].Offset;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }
}
