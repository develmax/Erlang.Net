using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record OutgoingFrameSlots(
        (int Size, int[] Slots)?[] Layouts,
        IReadOnlyDictionary<int, BeamOperand> Definitions,
        IReadOnlySet<int> RemovedInstructions
    );

    private byte[]? CompactTransientOutgoingSlots(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !code.Span.Contains(Move)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        return RewriteDisjointFrameLayouts(
            code,
            decoded.Body,
            decoded.StackOperands,
            atomicOnly: false,
            completeTrimsOnly: false,
            entriesToCompact: null,
            reuseOccupiedEntrySlots: false,
            onlyAllocation: null,
            transientOutgoingOnly: true
        );
    }

    private static OutgoingFrameSlots? PlanTransientOutgoingSlots(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end
    )
    {
        if (Enumerable.Range(start, end - start).Any(index => body[index].Definition.Opcode is
            TrimFrame or CatchEnter or TryEnter or DebugLine or ExecutableLine or LoopReceive
            or LoopReceiveEnd or Wait or WaitTimeout or RemoveMessage or ReceiveTimeout)
            || ReadDisjointFrameOwnership(body, start, end) is not { } ownership)
        {
            return null;
        }

        var layouts = new (int Size, int[] Slots)?[end - start];
        var definitions = new Dictionary<int, BeamOperand>();
        var removed = new HashSet<int>();
        BeamProjectionFlow? flow = null;
        foreach (var (allocation, uses) in ownership.Uses)
        {
            int width = uses.Length;
            if (width == 0 || body[allocation].Definition.Opcode is not (Allocate or AllocateHeap))
            {
                continue;
            }

            int[] owned = Enumerable.Range(start, end - start)
                .Where(index => ownership.Owners[index - start] == allocation).ToArray();
            for (int slot = width - 1; slot >= 0; slot--)
            {
                var planned = new Dictionary<int, BeamOperand>();
                var obsolete = new HashSet<int>();
                bool complete = true;
                foreach (int index in owned)
                {
                    BeamInstruction instruction = body[index];
                    if (instruction.Definition.Opcode == InitYRegisters || obsolete.Contains(index)
                        || !MentionsStackSlot(instruction, slot))
                    {
                        continue;
                    }

                    if (!IsOutgoingSlotDefinition(instruction, slot))
                    {
                        complete = false;
                        break;
                    }

                    if (FindOutgoingSlotReload(
                        body,
                        index,
                        end,
                        slot
                    ) is { } reload && ownership.Owners[reload.Index - start] == allocation)
                    {
                        planned.Add(index, reload.Destination);
                        obsolete.Add(reload.Index);
                    }
                    else if (instruction.Definition.Opcode == Move
                        && (flow ??= new BeamProjectionFlow(body)).IsDeferredSlotDeadAfterUse(
                            index,
                            start,
                            end,
                            instruction.Operands[1]
                        ))
                    {
                        obsolete.Add(index);
                    }
                    else
                    {
                        complete = false;
                        break;
                    }
                }

                if (!complete || obsolete.Count == 0)
                {
                    continue;
                }

                // The slot disappears from its complete owner. A dead save
                // can be removed without leaving an uninitialized GC root.
                int[] slots = Enumerable.Range(0, width)
                    .Select(index => index == slot ? -1 : index - (index > slot ? 1 : 0)).ToArray();
                layouts[allocation - start] = (width - 1, slots);
                foreach (int index in owned)
                {
                    layouts[index - start] = (width - 1, slots);
                }

                foreach (var (index, target) in planned)
                {
                    definitions.Add(index, target);
                }

                removed.UnionWith(obsolete);
                break;
            }
        }

        return removed.Count == 0 ? null : new(
            layouts,
            definitions,
            removed
        );
    }

    private static (int Index, int Call, BeamOperand Destination)? FindOutgoingSlotReload(
        IReadOnlyList<BeamInstruction> body,
        int definition,
        int end,
        int slot
    )
    {
        for (int index = definition + 1; index < end; index++)
        {
            BeamInstruction instruction = body[index];
            if (instruction is
                {
                    Definition.Opcode: Move,
                    Operands:
                    [
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } source,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } destination
                    ]
                } && source.Value == slot)
            {
                for (int before = definition + 1; before < index; before++)
                {
                    if (MentionsOutgoingX(body[before], destination))
                    {
                        return null;
                    }
                }

                return FindOutgoingSlotCall(
                    body,
                    index + 1,
                    end,
                    destination
                ) is int call ? (index, call, destination) : null;
            }

            if (instruction.Definition.Opcode is not (Move or Line or InitYRegisters or GetTupleElement) || MentionsStackSlot(instruction, slot))
            {
                return null;
            }
        }

        return null;
    }

    private static int? FindOutgoingSlotCall(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end,
        BeamOperand destination
    )
    {
        for (int index = start; index < end; index++)
        {
            BeamInstruction instruction = body[index];
            byte opcode = instruction.Definition.Opcode;
            if (ReadFixedOutgoingCallArity(instruction) is { } arity)
            {
                return destination.Value < arity ? index : null;
            }

            if (opcode is not (Move or Line or InitYRegisters) || MentionsOutgoingX(instruction, destination))
            {
                return null;
            }
        }

        return null;
    }

    private static BigInteger? ReadFixedOutgoingCallArity(BeamInstruction instruction) =>
        instruction.Definition.Opcode switch
        {
            LocalCall or ExternalCall or TailLocalCall or TailExternalCall
                or TailLocalCallWithFrame or TailExternalCallWithFrame => instruction.Operands[0].Value,
            DynamicApply or TailDynamicApply => instruction.Operands[0].Value + 2,
            _ => null
        };

    private static bool IsOutgoingSlotDefinition(BeamInstruction instruction, int slot) =>
        instruction is
        {
            Definition.Opcode: Move,
            Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null }, { Kind: BeamOperandParameters.Y, TypeIndex: null } target]
        } && target.Value == slot
        || instruction is
        {
            Definition.Opcode: GetTupleElement,
            Operands:
            [
            { Kind: BeamOperandParameters.X, TypeIndex: null },
            { Kind: BeamOperandParameters.Unsigned },
            { Kind: BeamOperandParameters.Y, TypeIndex: null } projection
            ]
        } && projection.Value == slot;

    private static bool MentionsStackSlot(BeamInstruction instruction, int slot) =>
        instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.Y && operand.Value == slot);

    private static bool MentionsOutgoingX(BeamInstruction instruction, BeamOperand destination) =>
        instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.X && operand.Value == destination.Value);
}
