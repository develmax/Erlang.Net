using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private enum OutgoingSlotRewrite
    {
        None,
        Forward,
        Rotate,
        Construct
    }

    private sealed record OutgoingFrameSlots(
        (int Size, int[] Slots)?[] Layouts,
        IReadOnlyDictionary<int, BeamOperand> Definitions,
        IReadOnlyDictionary<int, int> ProjectionRotations,
        IReadOnlyDictionary<int, (BeamOperand Root, int Live)> Constructors,
        IReadOnlySet<int> RemovedInstructions
    );

    private byte[]? CompactTransientOutgoingSlots(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !code.Span.Contains(Move))
        {
            return null;
        }

        byte[]? updated = Rewrite(code, OutgoingSlotRewrite.Forward);
        if (code.Span.Contains(GetTupleElement))
        {
            updated = Rewrite(updated is null ? code : updated, OutgoingSlotRewrite.Rotate) ?? updated;
        }

        if (code.Span.Contains(PutList) && code.Span.Contains(TestHeap))
        {
            updated = Rewrite(updated is null ? code : updated, OutgoingSlotRewrite.Construct) ?? updated;
        }

        return updated;

        byte[]? Rewrite(ReadOnlyMemory<byte> input, OutgoingSlotRewrite rewrite) =>
            DecodeLateAtomicProjectionSlots(input, labelCount) is { } decoded
                ? RewriteDisjointFrameLayouts(
                    input,
                    decoded.Body,
                    decoded.StackOperands,
                    atomicOnly: false,
                    completeTrimsOnly: false,
                    entriesToCompact: null,
                    reuseOccupiedEntrySlots: false,
                    onlyAllocation: null,
                    outgoingSlotRewrite: rewrite
                )
                : null;
    }

    private static OutgoingFrameSlots? PlanTransientOutgoingSlots(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end,
        OutgoingSlotRewrite rewrite
    )
    {
        if (Enumerable.Range(start, end - start).Any(index =>
            body[index].Definition.Opcode is (TrimFrame or CatchEnter or TryEnter or DebugLine or ExecutableLine
                or LoopReceive or LoopReceiveEnd or RemoveMessage)
            || rewrite != OutgoingSlotRewrite.Construct && body[index].Definition.Opcode is (Wait or WaitTimeout or ReceiveTimeout))
            || ReadDisjointFrameOwnership(body, start, end) is not { } ownership)
        {
            return null;
        }

        var layouts = new (int Size, int[] Slots)?[end - start];
        var definitions = new Dictionary<int, BeamOperand>();
        var rotations = new Dictionary<int, int>();
        var constructors = new Dictionary<int, (BeamOperand Root, int Live)>();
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
                var plannedRotations = new Dictionary<int, int>();
                var plannedConstructors = new Dictionary<int, (BeamOperand Root, int Live)>();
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

                    if (rewrite == OutgoingSlotRewrite.Construct
                        && ReadOutgoingListRoot(body, index, end) is { } constructor)
                    {
                        plannedConstructors.Add(index + 1, constructor);
                        obsolete.Add(index);
                        obsolete.Add(index + 2);
                    }
                    else if (rewrite != OutgoingSlotRewrite.Construct && FindOutgoingSlotReload(
                        body,
                        index,
                        end,
                        slot,
                        allowRotation: rewrite == OutgoingSlotRewrite.Rotate
                    ) is { } reload && ownership.Owners[reload.Index - start] == allocation)
                    {
                        obsolete.Add(reload.Index);
                        if (reload.RotationArity is int arity)
                        {
                            plannedRotations.Add(index, arity);
                            obsolete.UnionWith(Enumerable.Range(index + 1, arity - 1));
                        }
                        else
                        {
                            planned.Add(index, reload.Destination);
                        }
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

                if (!complete || obsolete.Count == 0
                    || rewrite == OutgoingSlotRewrite.Rotate && plannedRotations.Count == 0
                    || rewrite == OutgoingSlotRewrite.Construct && plannedConstructors.Count == 0)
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

                foreach (var (index, arity) in plannedRotations)
                {
                    rotations.Add(index, arity);
                }

                foreach (var (index, constructor) in plannedConstructors)
                {
                    constructors.Add(index, constructor);
                }

                removed.UnionWith(obsolete);
                break;
            }
        }

        return removed.Count == 0 ? null : new(
            layouts,
            definitions,
            rotations,
            constructors,
            removed
        );
    }

    private static (BeamOperand Root, int Live)? ReadOutgoingListRoot(
        IReadOnlyList<BeamInstruction> body,
        int save,
        int end
    )
    {
        if (save + 2 >= end || body[save] is not
            {
                Definition.Opcode: Move,
                Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } source, var slot]
            }
            || body[save + 1] is not { Definition.Opcode: TestHeap, Operands: [_, var live] }
            || source.Value > live.Value
            || body[save + 2] is not
            {
                Definition.Opcode: PutList,
                Operands: [var head, { Kind: BeamOperandParameters.Nil }, { Kind: BeamOperandParameters.X, TypeIndex: null }]
            } || head != slot)
        {
            return null;
        }

        // The preceding move proves the X value initialized, and no label
        // enters between it and the list. Extend the GC prefix by one at most.
        return (source, (int)BigInteger.Max(live.Value, source.Value + 1));
    }

    private static (int Index, int Call, BeamOperand Destination, int? RotationArity)? FindOutgoingSlotReload(
        IReadOnlyList<BeamInstruction> body,
        int definition,
        int end,
        int slot,
        bool allowRotation = false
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
                if (FindOutgoingSlotCall(
                    body,
                    index + 1,
                    end,
                    destination
                ) is not int call)
                {
                    return null;
                }

                for (int before = definition + 1; before < index; before++)
                {
                    if (MentionsOutgoingX(body[before], destination))
                    {
                        return allowRotation && ReadOutgoingProjectionRotation(
                            body,
                            definition,
                            index,
                            call,
                            destination
                        ) is int arity
                            ? (index, call, destination, arity)
                            : null;
                    }
                }

                return (index, call, destination, null);
            }

            if (instruction.Definition.Opcode is not (Move or Line or InitYRegisters or GetTupleElement) || MentionsStackSlot(instruction, slot))
            {
                return null;
            }
        }

        return null;
    }

    private static int? ReadOutgoingProjectionRotation(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int reload,
        int call,
        BeamOperand destination
    )
    {
        int arity = reload - start;
        if (arity < 3 || arity >= FirstReservedXRegister || destination.Value != 0
            || ReadFixedOutgoingCallArity(body[call]) != arity)
        {
            return null;
        }

        // Keep the tuple alive until its final read. The projected fields
        // are then in X and form one cycle for the outgoing arguments.
        for (int field = 0; field < arity; field++)
        {
            if (body[start + field] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } carrier, var element, var target]
                } || carrier != destination || element.Value != field
                || (field != 0 && (target.Kind != BeamOperandParameters.X || target.TypeIndex is not null || target.Value != field)))
            {
                return null;
            }
        }

        return arity;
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
            if (opcode == Send)
            {
                const int SendArgumentCount = 2;

                return destination.Value < SendArgumentCount ? index : null;
            }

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
