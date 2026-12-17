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

        if (code.Span.Contains(GetTupleElement) || code.Span.Contains(TailDynamicApply))
        {
            updated = EliminateProjectedTailFrames(updated is null ? code : updated, labelCount) ?? updated;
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

    // A straight-line frame containing only copies and checked projections
    // has no call to survive. Assign virtual registers to the projected
    // fields, reuse the tuple on its last read and order the parallel copy.
    private byte[]? EliminateProjectedTailFrames(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (!SsaTypeInferenceEnabled || !code.Span.Contains(Allocate)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var body = decoded.Body;
        BeamProjectionFlow? flow = null;
        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 0; index + 1 < body.Count; index++)
        {
            if (body[index] is not { Definition.Opcode: Allocate, Operands: [var width, var roots] }
                || roots.Value < 1 || roots.Value >= FirstReservedXRegister
                || body[index + 1].Definition.Opcode is not (Move or InitYRegisters or GetTupleElement))
            {
                continue;
            }

            int live = (int)roots.Value;
            var values = Enumerable.Range(0, live).ToDictionary(
                register => new BeamOperand(BeamOperandParameters.X, register),
                register => register
            );
            var fields = new List<BeamOperand>();
            int carrier = -1;
            int next = index + 1;
            for (; next < body.Count; next++)
            {
                var op = body[next];
                if (op.Definition.Opcode == InitYRegisters)
                {
                    foreach (var slot in op.Operands.Skip(1))
                    {
                        values.Remove(slot);
                    }

                    continue;
                }

                if (op.Definition.Opcode is not (Move or GetTupleElement)
                    || !values.TryGetValue(op.Operands[0], out int source)
                    || op.Operands[^1] is not { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } target)
                {
                    break;
                }

                if (op.Definition.Opcode == GetTupleElement)
                {
                    if (source >= live || carrier >= 0 && source != carrier
                        || live + fields.Count >= FirstReservedXRegister)
                    {
                        break;
                    }

                    carrier = source;
                    source = live + fields.Count;
                    fields.Add(op.Operands[1]);
                }

                values[target] = source;
            }

            // setup_args places a literal function name immediately after
            // the arguments and module. It cannot clobber any live X source.
            bool literalName = next < body.Count && body[next] is
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.Atom, Value.Sign: > 0 },
                { Kind: BeamOperandParameters.X, TypeIndex: null } name
                ]
            } && name.Value == live;
            int call = literalName ? next + 1 : next;
            while (call < body.Count && body[call].Definition.Opcode == Line)
            {
                call++;
            }

            if (width.Value.Sign > 0 && fields.Count <= 1 && call + 1 < body.Count
                && body[call] is { Definition.Opcode: TailDynamicApply, Operands: [var count, var frame] }
                && frame.Value == width.Value && count.Value + 2 == live + (literalName ? 1 : 0))
            {
                // A tail apply still needs its continuation frame. Prove a
                // bijection of value origins before removing any stack copies.
                // A single dominating projection can reuse its dead carrier.
                var order = new int[live];
                for (int target = 0; target < live; target++)
                {
                    int origin = values.GetValueOrDefault(new BeamOperand(BeamOperandParameters.X, target), -1);
                    order[target] = origin == carrier ? -1 : origin == live ? carrier : origin;
                }

                if (order.Contains(-1) || order.Distinct().Count() != live)
                {
                    continue;
                }

                if (fields.Count != 0 && !(flow ??= new BeamProjectionFlow(body)).HasCheckedTupleField(
                    index, new BeamOperand(BeamOperandParameters.X, carrier), fields[0]))
                {
                    continue;
                }

                output.Write(code.Span[copied..body[index].Offset]);
                output.WriteByte(Allocate);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 0);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, live);
                if (fields.Count != 0)
                {
                    output.WriteByte(GetTupleElement);
                    BeamCompactWriter.Write(output, XRegisterTag, carrier);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, fields[0].Value);
                    BeamCompactWriter.Write(output, XRegisterTag, carrier);
                }

                if (literalName)
                {
                    output.Write(code.Span[body[next].Offset..body[next + 1].Offset]);
                    next++;
                }

                WriteOutgoingCycles(output, order);
                output.Write(code.Span[body[next].Offset..body[call].Offset]);
                output.WriteByte(TailDynamicApply);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, count.Value);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 0);
                copied = body[call + 1].Offset;
                index = call;
                continue;
            }

            if (literalName)
            {
                continue;
            }

            int arity = live + fields.Count - 1;
            if (fields.Count < 2 || call + 1 >= body.Count || body[call] is not
                {
                    Definition.Opcode: TailLocalCallWithFrame or TailExternalCallWithFrame,
                    Operands: [var arguments, var callee, var release]
                } || arguments.Value != arity || release.Value != width.Value)
            {
                continue;
            }

            var tuple = new BeamOperand(BeamOperandParameters.X, carrier);
            flow ??= new BeamProjectionFlow(body);
            if (!flow.HasCheckedTupleField(index, tuple, fields.MaxBy(field => field.Value)!))
            {
                continue;
            }

            int[] sources = new int[arity];
            for (int destination = 0; destination < arity; destination++)
            {
                var argument = new BeamOperand(BeamOperandParameters.X, destination);
                int source = values.GetValueOrDefault(argument, -1);
                sources[destination] = source == carrier ? -1 : source == arity ? carrier : source;
            }

            if (sources.Contains(-1) || sources.Distinct().Count() != arity)
            {
                continue;
            }

            output.Write(code.Span[copied..body[index].Offset]);
            for (int field = 0; field < fields.Count; field++)
            {
                output.WriteByte(GetTupleElement);
                WriteRegister(output, tuple);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, fields[field].Value);
                BeamCompactWriter.Write(output, XRegisterTag, field == fields.Count - 1 ? carrier : live + field);
            }

            WriteOutgoingCycles(output, sources);
            output.Write(code.Span[body[next].Offset..body[call].Offset]);
            bool local = body[call].Definition.Opcode == TailLocalCallWithFrame;
            output.WriteByte(local ? TailLocalCall : TailExternalCall);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, arity);
            BeamCompactWriter.Write(output, local ? LabelTag : BeamWire.UnsignedTag, callee.Value);
            copied = body[call + 1].Offset;
            index = call;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private void WriteOutgoingCycles(Stream output, int[] sources)
    {
        var cycles = new Stack<List<int>>();
        for (int start = 0; start < sources.Length; start++)
        {
            if (sources[start] == start)
            {
                continue;
            }

            var cycle = new List<int>();
            int current = start;
            do
            {
                cycle.Add(current);
                int following = sources[current];
                sources[current] = current;
                current = following;
            } while (current != start);
            cycles.Push(cycle);
        }

        foreach (var cycle in cycles)
        {
            WriteCallArgumentCycle(output, cycle);
            highestOpcode = Math.Max(highestOpcode, Swap);
        }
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
