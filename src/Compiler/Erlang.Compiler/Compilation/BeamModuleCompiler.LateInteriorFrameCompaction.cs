using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? CompactLateUnusedInteriorSlots(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, stackOperands) = decoded;
        var entries = new HashSet<int>();
        int start = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            if (start < end && body[start] is { Definition.Opcode: Label, Operands: [var entry] }
                && HasUnusedInteriorSlot(body, start, end))
            {
                entries.Add((int)entry.Value);
            }

            start = end + 1;
        }

        var compacted = entries.Count == 0 ? null : RewriteDisjointFrames(
            code,
            body,
            stackOperands,
            atomicOnly: false,
            entriesToCompact: entries
        );
        if (compacted is null)
        {
            return RemoveTerminalTupleSaves(code, body);
        }

        return DecodeLateAtomicProjectionSlots(compacted, labelCount) is { Body: var updated }
            ? RemoveTerminalTupleSaves(compacted, updated) ?? compacted
            : compacted;
    }

    // A lifted temporary can become a save/restore pair when stack
    // compaction assigns the intervening constructor its final register.
    // The constructor must neither read nor write the temporary, and its
    // destination must leave the original argument live. The tail call
    // kills every X register beyond its argument list.
    private static byte[]? RemoveTerminalTupleSaves(ReadOnlyMemory<byte> code, IReadOnlyList<BeamInstruction> body)
    {
        using var output = new MemoryStream();
        int copied = 0;
        for (int i = 0; i + 3 < body.Count; i++)
        {
            if (body[i] is not
                {
                    Definition.Opcode: Move, Operands: [
                    { Kind: BeamOperandParameters.X } source, { Kind: BeamOperandParameters.X } temporary]
                }
                || body[i + 1] is not { Definition.Opcode: PutTuple, Operands: [var destination, ..] fields }
                || body[i + 2] is not { Definition.Opcode: Move, Operands: [var reload, var restored] }
                || !SameProjectionRegister(temporary, reload) || !SameProjectionRegister(source, restored)
                || SameProjectionRegister(destination, source) || fields.Any(field => SameProjectionRegister(field, temporary)))
            {
                continue;
            }

            int next = i + 3;
            while (next < body.Count && body[next].Definition.Opcode == Line)
            {
                next++;
            }

            if (next >= body.Count || body[next] is not
                {
                    Definition.Opcode: TailLocalCall or TailExternalCall or TailLocalCallWithFrame or TailExternalCallWithFrame,
                    Operands: [var arity, ..]
                }
                || temporary.Value < arity.Value || source.Value >= arity.Value)
            {
                continue;
            }

            output.Write(code.Span[copied..body[i].Offset]);
            output.Write(code.Span[body[i + 1].Offset..body[i + 2].Offset]);
            copied = body[i + 3].Offset;
            i += 2;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static bool HasUnusedInteriorSlot(IReadOnlyList<BeamInstruction> body, int start, int end)
    {
        int frame = -1;
        int largest = -1;
        var used = new HashSet<int>();
        for (int index = start; index < end; index++)
        {
            BeamInstruction instruction = body[index];
            byte opcode = instruction.Definition.Opcode;
            if (opcode is TrimFrame or CatchEnter or TryEnter or DebugLine or ExecutableLine)
            {
                return false;
            }

            if (opcode is Allocate or AllocateHeap)
            {
                if (frame >= 0)
                {
                    return false;
                }

                frame = (int)instruction.Operands[0].Value;
            }
            else if (opcode != InitYRegisters && instruction is not
            {
                Definition.Opcode: Move,
                Operands: [{ Kind: BeamOperandParameters.X }, { Kind: BeamOperandParameters.Y }]
            })
            {
                foreach (var operand in instruction.Operands)
                {
                    if (operand.Kind == BeamOperandParameters.Y)
                    {
                        int register = (int)operand.Value;
                        used.Add(register);
                        largest = Math.Max(register, largest);
                    }
                }
            }
        }

        // A late per-value rewrite can remove the last read of a slot while
        // leaving the other frame slots and instruction order in place.
        return largest < frame && used.Count < largest + 1;
    }
}
