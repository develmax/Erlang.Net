using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ScheduleProjectedClosureCall(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(MakeFun)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        var x1 = new BeamOperand(BeamOperandParameters.X, 1);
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
            (int[] Owners, Dictionary<int, bool[]> Uses)? frames = null;
            for (int allocation = start + 1; allocation + 8 < end; allocation++)
            {
                if (body[allocation] is not
                    {
                        Definition.Opcode: Allocate, Operands: [var width, { Value.Sign: > 0 }]
                    } || width.Value < 3 || width.Value > BeamOperandParameters.MaximumRegister)
                {
                    continue;
                }

                int projection = allocation + 1;
                if (body[projection].Definition.Opcode == InitYRegisters)
                {
                    projection++;
                }

                int heap = projection + 2;
                int make = heap + 1;
                int setup = make + 1;
                int call = setup + 2;
                if (call >= end || !IsSavedProjection(
                    body[projection],
                    x0,
                    out var indexA,
                    out var slotA
                )
                    || !IsSavedProjection(
                        body[projection + 1],
                        x0,
                        out var indexB,
                        out var slotB
                    )
                    || slotA == slotB || body[heap] is not
                    {
                        Definition.Opcode: TestHeap, Operands: [_, { Value.IsZero: true }]
                    } || body[make] is not
                    {
                        Definition.Opcode: MakeFun,
                        Operands: [_, { Kind: BeamOperandParameters.Y, TypeIndex: null } closure, { Value.IsOne: true }, var capture]
                    } || closure == slotA || closure == slotB || (capture != slotA && capture != slotB))
                {
                    continue;
                }

                BeamOperand value = capture == slotA ? slotB : slotA;
                bool closureInX0 = LoadsArguments(x0, x1);
                if (!closureInX0 && !LoadsArguments(x1, x0))
                {
                    continue;
                }

                while (call < end && body[call].Definition.Opcode == Line)
                {
                    call++;
                }

                if (call >= end || body[call] is not
                    { Definition.Opcode: LocalCall or ExternalCall, Operands: [{ Value: var arity }, _] } || arity != 2
                    || !ReadCallFrame(
                        body,
                        allocation + 1,
                        end,
                        (int)width.Value,
                        out var lastUse,
                        out int release
                    ) || lastUse.Any(use => use >= call)
                    || (frames ??= ReadDisjointFrameOwnership(
                        body,
                        start,
                        end,
                        trackSiblingTrimEpochs: true
                    )) is not { } owned
                    || !Enumerable.Range(allocation + 1, release - allocation)
                        .All(index => owned.Owners[index - start] == allocation))
                {
                    continue;
                }

                // Collection roots the checked tuple. Its field reads and the
                // closure construction need only the outgoing registers.
                output.Write(code.Span[copied..body[allocation].Offset]);
                output.WriteByte(AllocateHeap);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 0);
                output.Write(code.Span[(body[heap].Offset + 1)..(body[make].Offset - 1)]);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
                WriteField(capture == slotA ? indexA : indexB, x1);
                var cursor = new BeamCursor(code[(body[make].Offset + 1)..body[setup].Offset]);
                _ = BeamCompactReader.Read(cursor);
                output.Write(code.Span[body[make].Offset..(body[make].Offset + 1 + cursor.Position)]);
                WriteRegister(output, x1);
                output.WriteByte(ExtendedListOperand);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
                WriteRegister(output, x1);
                WriteField(capture == slotA ? indexB : indexA, x0);
                if (closureInX0)
                {
                    output.WriteByte(Swap);
                    WriteRegister(output, x0);
                    WriteRegister(output, x1);
                }

                copied = WritePostCallProjectionOperand(
                    output,
                    code,
                    body[release].Offset,
                    body[setup + 2].Offset,
                    LinearFrameSizeOperand(body[release].Definition.Opcode),
                    0
                );
                allocation = release;

                bool LoadsArguments(BeamOperand closureArgument, BeamOperand valueArgument) =>
                    IsMove(body[setup], closure, closureArgument) && IsMove(body[setup + 1], value, valueArgument)
                    || IsMove(body[setup], value, valueArgument) && IsMove(body[setup + 1], closure, closureArgument);
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void WriteField(BeamOperand index, BeamOperand destination)
        {
            output.WriteByte(GetTupleElement);
            WriteRegister(output, x0);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, index.Value);
            WriteRegister(output, destination);
        }
    }

    private static bool IsSavedProjection(
        BeamInstruction instruction,
        BeamOperand source,
        out BeamOperand index,
        out BeamOperand slot
    )
    {
        if (instruction is
            {
                Definition.Opcode: GetTupleElement,
                Operands: [var tuple, var field, { Kind: BeamOperandParameters.Y, TypeIndex: null } destination]
            } && tuple == source)
        {
            index = field;
            slot = destination;

            return true;
        }

        index = slot = default!;

        return false;
    }

    private byte[]? RedirectPreCallClosureDestinations(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(MakeFun)
            || !code.Span.Contains(Move)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, operands) = decoded;
        var edits = new List<CodeEdit>();
        var swaps = new List<int>();
        var entries = new HashSet<int>();
        BeamProjectionFlow? flow = null;
        int start = 0;
        bool hasClosure = false;
        for (int end = 0; end < body.Count; end++)
        {
            byte opcode = body[end].Definition.Opcode;
            if (opcode is not (FunctionInfo or EndCode))
            {
                hasClosure |= opcode == MakeFun;

                continue;
            }

            if (hasClosure && start < end && body[start] is { Definition.Opcode: Label, Operands: [var label] }
                && ReadPreCallClosureDestination(body, start, end) is { } plan
                && ReadDisjointFrameOwnership(body, start, end) is { } frame && frame.Uses.Count == 1)
            {
                int allocation = frame.Uses.Keys.Single();
                if (frame.Owners[plan.Make - start] == allocation
                    && frame.Owners[plan.Reload - start] == allocation
                    && frame.Owners[plan.Call - start] == allocation
                    && HasRetainedPreCallRoot(
                        body,
                        flow ??= new BeamProjectionFlow(body),
                        plan.Call,
                        end
                    ))
                {
                    int operand = FirstStackOperandAtOrAfter(operands, body[plan.Make].Offset);
                    int limit = body[plan.Make + 1].Offset;
                    while (operand < operands.Count && operands[operand].Start < limit)
                    {
                        var (from, to, slot) = operands[operand++];
                        if (slot != plan.Slot)
                        {
                            continue;
                        }

                        edits.Add(new(
                            from,
                            to,
                            XRegisterTag,
                            plan.Outgoing
                        ));
                        edits.Add(new(
                            body[plan.Reload].Offset,
                            body[plan.Reload + 1].Offset,
                            0,
                            0,
                            IsRemoval: true
                        ));
                        entries.Add((int)label.Value);
                        break;
                    }
                }
            }

            if (hasClosure && start < end && body[start] is { Definition.Opcode: Label, Operands: [var entry] }
                && !entries.Contains((int)entry.Value)
                && ReadPreCallClosureInput(body, start, end) is { } input
                && ReadDisjointFrameOwnership(body, start, end) is { } inputFrame && inputFrame.Uses.Count == 1)
            {
                int allocation = inputFrame.Uses.Keys.Single();
                if (inputFrame.Owners[input.Spill - start] == allocation
                    && inputFrame.Owners[input.Make - start] == allocation
                    && inputFrame.Owners[input.Call - start] == allocation)
                {
                    AddPreCallClosureInputEdits(
                        code,
                        body,
                        operands,
                        input,
                        edits
                    );
                    swaps.Add(body[input.Reload].Offset);
                    entries.Add((int)entry.Value);
                }
            }

            start = end + 1;
            hasClosure = false;
        }

        if (swaps.Count != 0)
        {
            byte[] swapped = code.ToArray();
            foreach (int reload in swaps)
            {
                swapped[reload] = Swap;
            }

            code = swapped;
        }

        if (ApplyDuplicatedFrameReadEdits(code, edits) is not { } rewritten
            || DecodeLateAtomicProjectionSlots(rewritten, labelCount) is not { } updated)
        {
            return null;
        }

        return RewriteDisjointFrames(
            rewritten,
            updated.Body,
            updated.StackOperands,
            atomicOnly: false,
            entriesToCompact: entries
        );
    }

    private static (int Make, int Reload, int Call, int Slot, int Outgoing)? ReadPreCallClosureDestination(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end
    )
    {
        if (ReadFirstPreCallFrameReferences(body, start, end) is not { } plan)
        {
            return null;
        }

        (int Make, int Reload, int Call, int Slot, int Outgoing)? result = null;
        foreach (var (slot, (make, reload, count)) in plan.References)
        {
            if (count != 2 || make >= reload || reload >= plan.Call || body[make] is not
                {
                    Definition.Opcode: MakeFun,
                    Operands: [
                    _,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } saved,
                    { Kind: BeamOperandParameters.Count },
                    ..
                    ]
                }
                || saved.Value != slot || body[reload] is not
                {
                    Definition.Opcode: Move,
                    Operands: [var load, { Kind: BeamOperandParameters.X, TypeIndex: null } outgoing]
                }
                || load != saved || outgoing.Value >= body[plan.Call].Operands[0].Value
                || !IsPreCallClosureCorridor(
                    body,
                    make,
                    reload,
                    plan.Call,
                    saved,
                    outgoing
                ))
            {
                continue;
            }

            if (result is not null)
            {
                return null;
            }

            result = (make, reload, plan.Call, slot, (int)outgoing.Value);
        }

        return result;
    }

    private static bool IsPreCallClosureCorridor(
        IReadOnlyList<BeamInstruction> body,
        int make,
        int reload,
        int call,
        BeamOperand saved,
        BeamOperand outgoing
    )
    {
        // make_fun3 uses an existing heap reservation. Moving its destination
        // earlier than the reload must leave every intervening X read intact.
        if (body[make].Operands.Skip(3).Any(operand => SameProjectionRegister(operand, outgoing)))
        {
            return false;
        }

        for (int index = make + 1; index < call; index++)
        {
            if (index == reload)
            {
                continue;
            }

            var instruction = body[index];
            if (instruction.Definition.Opcode is InitYRegisters)
            {
                if (index < reload && instruction.Operands.Skip(1).Any(operand => SameProjectionRegister(operand, saved)))
                {
                    return false;
                }

                continue;
            }

            if (instruction.Definition.Opcode is not
                (Line or Move or Swap or GetTupleElement or GetList or GetHead or GetTail or PutTuple or PutList))
            {
                return false;
            }

            int writes = ReadPreCallAliasWriteMask(instruction);
            for (int position = 0; position < instruction.Operands.Count; position++)
            {
                if (SameProjectionRegister(instruction.Operands[position], outgoing)
                    && (index < reload || position < sizeof(int) * 8 && (writes & (1 << position)) != 0))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private sealed record PreCallClosureInput(
        int Spill,
        int Make,
        int Reload,
        int Call,
        BeamOperand Saved,
        BeamOperand Input,
        BeamOperand Outgoing
    );

    private static PreCallClosureInput? ReadPreCallClosureInput(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end
    )
    {
        if (ReadFirstPreCallFrameReferences(
            body,
            start,
            end,
            allowLaterCalls: true
        ) is not { } plan)
        {
            return null;
        }

        int arity = (int)body[plan.Call].Operands[0].Value;
        foreach (var (slot, (spill, reload, _)) in plan.References)
        {
            if (spill >= reload || reload >= plan.Call || body[spill] is not
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } input,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null }
                    ]
                }
                || body[reload] is not
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } saved,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } outgoing
                    ]
                } || saved.Value != slot || input == outgoing || input.Value >= arity || outgoing.Value >= arity)
            {
                continue;
            }

            int make = AfterLines(spill);
            if (make >= reload || body[make] is not
                {
                    Definition.Opcode: MakeFun,
                    Operands: [_, var destination, { Kind: BeamOperandParameters.Count }, ..]
                }
                || destination != input || AfterLines(make) != reload || AfterLines(reload) != plan.Call)
            {
                continue;
            }

            // make_fun3 uses the preceding heap reservation and reads its
            // environment before writing its destination.
            return new(
                spill,
                make,
                reload,
                plan.Call,
                saved,
                input,
                outgoing
            );
        }

        return null;

        int AfterLines(int instruction)
        {
            int next = instruction + 1;
            while (next < plan.Call && body[next].Definition.Opcode == Line)
            {
                next++;
            }

            return next;
        }
    }

    private static void AddPreCallClosureInputEdits(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<(int Start, int End, int Slot)> stackOperands,
        PreCallClosureInput plan,
        List<CodeEdit> edits
    )
    {
        edits.Add(new(
            body[plan.Spill].Offset,
            body[plan.Spill + 1].Offset,
            0,
            0,
            IsRemoval: true
        ));

        int make = body[plan.Make].Offset + 1;
        int makeEnd = body[plan.Make + 1].Offset;
        var cursor = new BeamCursor(code[make..makeEnd]);
        _ = BeamCompactReader.Read(cursor);
        int destination = make + cursor.Position;
        _ = BeamCompactReader.Read(cursor);
        edits.Add(new(
            destination,
            make + cursor.Position,
            XRegisterTag,
            (int)plan.Outgoing.Value
        ));
        int operand = FirstStackOperandAtOrAfter(stackOperands, make + cursor.Position);
        while (operand < stackOperands.Count && stackOperands[operand].Start < makeEnd)
        {
            var (from, to, slot) = stackOperands[operand++];
            if (slot == plan.Saved.Value)
            {
                edits.Add(new(
                    from,
                    to,
                    XRegisterTag,
                    (int)plan.Input.Value
                ));
            }
        }

        int register = body[plan.Reload].Offset + 1;
        var reload = new BeamCursor(code[register..body[plan.Reload + 1].Offset]);
        _ = BeamCompactReader.Read(reload);
        edits.Add(new(
            register,
            register + reload.Position,
            XRegisterTag,
            (int)plan.Input.Value
        ));
    }
}
