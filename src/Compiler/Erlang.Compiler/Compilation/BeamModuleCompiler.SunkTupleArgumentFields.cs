using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record OutgoingField(
        int Projection,
        int Load,
        BeamOperand Source,
        BeamOperand Field,
        BeamOperand Argument
    );

    private byte[]? SinkOwnedTupleArgumentFields(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(GetTupleElement)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        return RewriteOwnedTupleArgumentFields(code, decoded.Body, decoded.StackOperands);
    }

    // beam_ssa_opt:filter_gc_deflocs retains a shared tuple when
    // several projections cross calls. Follow the physical slot numbers
    // through trim instructions, but never across an alternative entry.
    private byte[]? SinkLinearTupleCalls(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(GetTupleElement)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        var input = new BeamOperand(BeamOperandParameters.X, 0);
        var saved = new BeamOperand(BeamOperandParameters.Y, 0);
        var scratch = new BeamOperand(BeamOperandParameters.X, 1);
        for (int i = 0; i + 2 < body.Count; i++)
        {
            if (body[i] is not { Definition.Opcode: Allocate or AllocateHeap, Operands: [var width, .., { Value.IsOne: true }] }
                || width.Value < 1 || width.Value > BeamOperandParameters.MaximumRegister
                || body[i + 1] is not { Definition.Opcode: GetTupleElement, Operands: [var tuple, var field, var slot] }
                || tuple != input || slot.Kind != BeamOperandParameters.Y)
            {
                continue;
            }

            if (width.Value.IsOne && slot == saved)
            {
                int call = i + 2;
                while (call < body.Count && body[call].Definition.Opcode is Line or Move or PutList
                    && body[call].Operands.All(item => item.Kind != BeamOperandParameters.Y))
                {
                    call++;
                }

                // A pair built on the successful edge can read the field
                // after the heap check. Keep the original tuple rooted
                // during argument preparation, the call and collection.
                if (call + 4 >= body.Count || body[call].Definition.Opcode is not (LocalCall or ExternalCall)
                    || body[call + 1] is not { Definition.Opcode: TestHeap, Operands: [_, { Value.IsOne: true }] }
                    || body[call + 2] is not { Definition.Opcode: PutTuple, Operands: [var result, _, var head, var tail] }
                    || result != input || head != input || tail != saved
                    || body[call + 3] is not { Definition.Opcode: Deallocate, Operands: [{ Value.IsOne: true }] }
                    || body[call + 4].Definition.Opcode != Return)
                {
                    continue;
                }

                output.Write(code.Span[copied..body[i + 1].Offset]);
                SaveTuple(output);
                output.Write(code.Span[body[i + 2].Offset..body[call + 2].Offset]);
                LoadField(output, field);
                output.WriteByte(PutTuple);
                WriteRegister(output, input);
                output.WriteByte(ExtendedListOperand);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 2);
                WriteRegister(output, input);
                WriteRegister(output, scratch);
                copied = body[call + 3].Offset;
                i = call + 4;
            }
            else if (body[i].Definition.Opcode == Allocate && width.Value >= 3)
            {
                using var plan = new MemoryStream();
                int end = PlanChain(plan, i, (int)width.Value);
                if (end < 0)
                {
                    continue;
                }

                output.Write(code.Span[copied..body[i].Offset]);
                output.Write(plan.ToArray());
                highestOpcode = Math.Max(highestOpcode, Swap);
                copied = body[end].Offset;
                i = end - 1;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        int PlanChain(Stream plan, int allocation, int count)
        {
            int index = allocation + 1;
            var fields = new Dictionary<int, BeamOperand>();
            while (index < body.Count && body[index] is
                { Definition.Opcode: GetTupleElement, Operands: [var source, var position, { Kind: BeamOperandParameters.Y } destination] })
            {
                if (source != input || destination.Value >= count || !fields.TryAdd((int)destination.Value, position))
                {
                    return -1;
                }

                index++;
            }

            if (fields.Count != count || index + 2 >= body.Count
                || body[index] is not { Definition.Opcode: TestHeap, Operands: [.., { Value.IsZero: true }] }
                || body[index + 1] is not { Definition.Opcode: MakeFun, Operands: [_, var closure, ..] } || closure != input
                || body[index + 1].Operands.Any(item => item.Kind == BeamOperandParameters.Y))
            {
                return -1;
            }

            // Copy the allocation descriptor unchanged. The compact live
            // count zero occupies one byte and becomes one at allocation.
            plan.WriteByte(AllocateHeap);
            BeamCompactWriter.Write(plan, BeamWire.UnsignedTag, 1);
            plan.Write(code.Span[(body[index].Offset + 1)..(body[index + 1].Offset - 1)]);
            BeamCompactWriter.Write(plan, BeamWire.UnsignedTag, 1);
            SaveTuple(plan);
            plan.Write(code.Span[body[index + 1].Offset..body[index + 2].Offset]);
            index += 2;
            int removed = 0;
            while (fields.Count > 0)
            {
                bool exchange = fields.Count < count;
                if (exchange)
                {
                    if (index >= body.Count || body[index] is not { Definition.Opcode: Move, Operands: [var from, var to] }
                        || from != input || to != scratch)
                    {
                        return -1;
                    }

                    index++;
                }

                if (index >= body.Count || body[index] is not
                    { Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.Y } read, var argument] }
                    || argument != (exchange ? input : scratch) || !fields.Remove(removed + (int)read.Value, out var offset))
                {
                    return -1;
                }

                LoadField(plan, offset);
                if (exchange)
                {
                    plan.WriteByte(Swap);
                    WriteRegister(plan, input);
                    WriteRegister(plan, scratch);
                }

                index++;
                if (index < body.Count && body[index] is { Definition.Opcode: TrimFrame, Operands: [var drop, var keep] })
                {
                    removed += (int)drop.Value;
                    if (keep.Value != count - removed || fields.Keys.Any(key => key < removed))
                    {
                        return -1;
                    }

                    index++;
                }

                if (fields.Count == 0)
                {
                    if (removed != count)
                    {
                        return -1;
                    }

                    plan.WriteByte(TrimFrame);
                    BeamCompactWriter.Write(plan, BeamWire.UnsignedTag, 1);
                    BeamCompactWriter.Write(plan, BeamWire.UnsignedTag, 0);
                }

                int first = index;
                while (index < body.Count && body[index].Definition.Opcode == Line)
                {
                    index++;
                }

                if (index + 1 >= body.Count || body[index] is not
                    { Definition.Opcode: LocalCall or ExternalCall, Operands: [var arity, _] } || arity.Value != 2)
                {
                    return -1;
                }

                index++;
                plan.Write(code.Span[body[first].Offset..body[index].Offset]);
            }

            return index;
        }

        void SaveTuple(Stream target)
        {
            target.WriteByte(Move);
            WriteRegister(target, input);
            WriteRegister(target, saved);
        }

        void LoadField(Stream target, BeamOperand field)
        {
            target.WriteByte(GetTupleElement);
            WriteRegister(target, saved);
            BeamCompactWriter.Write(target, BeamWire.UnsignedTag, field.Value);
            WriteRegister(target, scratch);
        }
    }

    private static byte[]? RewriteOwnedTupleArgumentFields(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<(int Start, int End, int Slot)> stack
    )
    {
        using var output = new MemoryStream();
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
            if (!Enumerable.Range(start, end - start).Any(index =>
                    body[index] is { Definition.Opcode: GetTupleElement, Operands: [.., { Kind: BeamOperandParameters.Y }] })
                || ReadDisjointFrameOwnership(
                    body,
                    start,
                    end,
                    trackSiblingTrimEpochs: true
                ) is not { } ownership)
            {
                continue;
            }

            foreach (int allocation in ownership.Uses.Keys.Order())
            {
                int width = ownership.Uses[allocation].Length;
                int release = Array.LastIndexOf(ownership.Owners, allocation) + start;
                if (width < 2 || body[allocation].Definition.Opcode != Allocate || release < allocation + 4
                    || release + 1 >= end || body[release].Definition.Opcode != Deallocate
                    || body[release + 1].Definition.Opcode != Return
                    || Enumerable.Range(allocation + 1, release - allocation).Any(index =>
                        ownership.Owners[index - start] != allocation || body[index].Definition.Opcode == Label)
                    || PlanOwnedTupleArgumentFields(
                        body,
                        allocation,
                        release
                    ) is not { Count: > 0 } fields)
                {
                    continue;
                }

                var projections = fields.Values.Select(field => field.Projection).ToHashSet();
                var loads = fields.Values.ToDictionary(field => field.Load);
                int operand = FirstStackOperandAtOrAfter(stack, body[allocation].Offset);
                for (int index = allocation; index <= release; index++)
                {
                    int from = body[index].Offset;
                    int next = body[index + 1].Offset;
                    while (operand < stack.Count && stack[operand].Start < from)
                    {
                        operand++;
                    }

                    if (projections.Contains(index) || loads.TryGetValue(index, out _))
                    {
                        output.Write(code.Span[copied..from]);
                        if (loads.TryGetValue(index, out var field))
                        {
                            output.WriteByte(GetTupleElement);
                            if (field.Source.Kind == BeamOperandParameters.Y)
                            {
                                BeamCompactWriter.Write(output, YRegisterTag, Remap((int)field.Source.Value));
                            }
                            else
                            {
                                WriteRegister(output, field.Source);
                            }

                            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, field.Field.Value);
                            WriteRegister(output, field.Argument);
                        }

                        copied = next;
                        continue;
                    }

                    if (body[index].Definition.Opcode == InitYRegisters)
                    {
                        output.Write(code.Span[copied..from]);
                        WriteFrameInitialization(
                            output,
                            body[index].Operands.Skip(1).Select(item => (int)item.Value)
                                .Where(slot => !fields.ContainsKey(slot)).Select(Remap).ToArray()
                        );
                        copied = next;
                        continue;
                    }

                    if (index == allocation || index == release)
                    {
                        copied = WritePostCallProjectionOperand(
                            output,
                            code,
                            from,
                            copied,
                            0,
                            width - fields.Count
                        );
                    }

                    while (operand < stack.Count && stack[operand].Start < next)
                    {
                        var (first, after, slot) = stack[operand++];
                        output.Write(code.Span[copied..first]);
                        BeamCompactWriter.Write(output, YRegisterTag, Remap(slot));
                        copied = after;
                    }
                }

                int Remap(int slot) => slot - fields.Keys.Count(removed => removed < slot);
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static Dictionary<int, OutgoingField> PlanOwnedTupleArgumentFields(
        IReadOnlyList<BeamInstruction> body,
        int allocation,
        int release
    )
    {
        var fields = new Dictionary<int, OutgoingField>();
        for (int projection = allocation + 1; projection < release - 1; projection++)
        {
            if (body[projection] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [
                    { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } tuple,
                    { Kind: BeamOperandParameters.Unsigned } index,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } saved
                    ]
                } || tuple == saved)
            {
                continue;
            }

            // Before the argument copy, only pure setup operations may
            // intervene and none may change the original tuple carrier.
            int load = projection + 1;
            while (load < release && ReadPureTupleArgumentSetup(body[load], tuple, saved))
            {
                load++;
            }

            if (load >= release || body[load] is not
                {
                    Definition.Opcode: Move,
                    Operands: [var through, { Kind: BeamOperandParameters.X, TypeIndex: null } argument]
                } || through != saved)
            {
                continue;
            }

            int call = load + 1;
            while (call < release && ReadPureTupleArgumentSetup(
                body[call],
                argument,
                saved,
                afterCopy: true
            ))
            {
                call++;
            }

            if (call >= release || body[call].Definition.Opcode is not (LocalCall or ExternalCall)
                || body[call].Operands[0].Value <= argument.Value
                || Enumerable.Range(allocation + 1, release - allocation - 1).Any(position =>
                    position != projection && position != load && body[position].Definition.Opcode != InitYRegisters
                    && body[position].Operands.Any(item => SameProjectionRegister(item, saved))))
            {
                continue;
            }

            fields.Add((int)saved.Value, new OutgoingField(
                projection,
                load,
                tuple,
                index,
                argument
            ));
        }

        return fields;
    }

    private static bool ReadPureTupleArgumentSetup(
        BeamInstruction instruction,
        BeamOperand preserved,
        BeamOperand saved,
        bool afterCopy = false
    ) =>
        instruction.Definition.Opcode switch
        {
            Line => true,
            InitYRegisters => !instruction.Operands.Any(item =>
                SameProjectionRegister(item, preserved) || !afterCopy && SameProjectionRegister(item, saved)),
            Move or GetTupleElement => !SameProjectionRegister(instruction.Operands[^1], preserved)
                && !instruction.Operands.Any(item => SameProjectionRegister(item, saved)),
            _ => false
        };
}
