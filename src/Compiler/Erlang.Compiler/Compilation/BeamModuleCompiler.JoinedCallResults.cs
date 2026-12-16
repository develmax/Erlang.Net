using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // Materialize call-result phis on their incoming edges. Keep a phi
    // consumed immediately by the next call in its outgoing X register.
    private byte[]? PlaceJoinedCallResults(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(Jump)
            || !code.Span.Contains(InitYRegisters)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
            return null;

        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        var flow = new BeamProjectionFlow(body);
        var sources = ReadEmittedCaseFailureLocations();
        var replacements = new Dictionary<int, Action<Stream>>();
        int start = 0;
        for (int boundary = 0; boundary < body.Count; boundary++)
        {
            if (body[boundary].Definition.Opcode is not (FunctionInfo or EndCode))
                continue;

            int entry = start;
            start = boundary + 1;
            if (entry + 3 >= boundary || body[entry].Definition.Opcode != Label || !HasUnprotectedCallKillSchedule(body, entry)
                || body[entry + 1].Definition.Opcode != Allocate || body[entry + 2] is not { Definition.Opcode: InitYRegisters } init
                || flow.HasBackEdgeInRange(entry, boundary)
                || Enumerable.Range(entry + 2, boundary - entry - 2).Any(i => body[i].Definition.Opcode is Allocate or AllocateHeap))
                continue;

            var saves = new List<(int Jump, int Join, BeamOperand Slot, bool Clear)>();
            var forwarded = new List<(int Jump, int Join, BeamOperand Arg, int Reload)>();
            for (int jump = entry + 4; jump + 4 < boundary; jump++)
            {
                if (body[jump].Definition.Opcode == TrimFrame)
                    break;

                if (body[jump] is not { Definition.Opcode: Jump, Operands: [var label] }
                    || body[jump + 1].Definition.Opcode != Label
                    || !flow.TryGetForwardLabel(jump, (int)label.Value, out int join)
                    || join <= jump + 2 || join + 2 >= boundary
                    || !flow.TryGetExclusiveForwardTarget(
                        jump,
                        join - 1,
                        (int)label.Value,
                        out _
                    )
                    || body[join - 1].Definition.Opcode is not (LocalCall or ExternalCall)
                    || body[join + 1] is not
                    {
                        Definition.Opcode: Move, Operands: [var result,
                        { Kind: BeamOperandParameters.Y, TypeIndex: null } slot]
                    } || result != x0
                    || Enumerable.Range(jump + 2, join - jump - 3).Any(i =>
                        body[i].Definition.Opcode is not (Line or Move or InitYRegisters)))
                    continue;

                if (body[jump - 1].Definition.Opcode is LocalCall or ExternalCall)
                {
                    bool before = false;
                    for (int i = jump - 2; i > entry && body[i].Definition.Opcode is Line or Move or InitYRegisters or LocalCall or ExternalCall; i--)
                    {
                        if (body[i].Operands.Any(op => SameProjectionRegister(op, slot)))
                        {
                            before = body[i].Definition.Opcode == InitYRegisters;
                            break;
                        }
                    }

                    bool clear = before && !Enumerable.Range(jump + 2, join - jump - 3)
                        .Any(i => body[i].Operands.Any(op => SameProjectionRegister(op, slot)));
                    saves.Add((jump, join, slot, clear));
                    continue;
                }

                // The choice carries a literal on one edge and an ordinary
                // call on the other. The old Y must be dead on both edges.
                if (join + 5 >= boundary || body[jump - 1] is not { Definition.Opcode: Move, Operands: [var literal, var destination] }
                    || !IsNonRegisterValue(literal) || destination != x0
                    || body[join + 2] is not
                    {
                        Definition.Opcode: Move, Operands: [var read,
                        { Kind: BeamOperandParameters.X, TypeIndex: null } argument]
                    }
                    || read != slot || argument == x0
                    || body[join + 3] is not { Definition.Opcode: InitYRegisters, Operands: [_, var killed] } || killed != slot
                    || body[join + 4] is not { Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.Y } next, var overwritten] }
                    || next == slot || overwritten != x0
                    || !init.Operands.Skip(1).Contains(slot)
                    || Enumerable.Range(entry + 3, join - entry - 3).Any(i =>
                        body[i].Operands.Any(op => SameProjectionRegister(op, slot))))
                    continue;

                int consumer = join + 5;
                while (consumer < boundary && body[consumer].Definition.Opcode == Line)
                    consumer++;

                if (consumer < boundary && body[consumer] is { Definition.Opcode: LocalCall or ExternalCall, Operands: [var argc, _] }
                    && argument.Value < argc.Value)
                {
                    // The next call may save its result in the vacated slot.
                    // A parallel argument shuffle can then read that result
                    // directly while both copies still hold the same value.
                    int reload = -1;
                    if (consumer + 1 < boundary
                        && body[consumer + 1] is { Definition.Opcode: Move, Operands: [var from, var to] }
                        && from == x0 && to == slot)
                    {
                        for (int i = consumer + 2; i < boundary; i++)
                        {
                            if (body[i] is not { Definition.Opcode: Move, Operands: [var input, var output] })
                            {
                                break;
                            }

                            if (output == x0 && input == slot)
                            {
                                reload = i;
                                break;
                            }

                            if (SameProjectionRegister(output, x0) || SameProjectionRegister(output, slot))
                            {
                                break;
                            }
                        }
                    }

                    forwarded.Add((jump, join, argument, reload));
                }
            }

            if (saves.Count == 0 || forwarded.Count == 0)
                continue;

            foreach (var (jump, join, slot, clear) in saves)
            {
                replacements.Add(jump, output =>
                {
                    WriteMove(output, x0, slot);
                    Copy(output, jump);
                });
                if (clear)
                {
                    replacements.Add(jump + 1, output =>
                    {
                        Copy(output, jump + 1);
                        WriteFrameInitialization(output, [(int)slot.Value]);
                    });
                }

                replacements.Add(join, output =>
                {
                    WriteMove(output, x0, slot);
                    Copy(output, join);
                });
                replacements.Add(join + 1, _ => { });
            }

            foreach (var (jump, join, argument, reload) in forwarded)
            {
                replacements.Add(
                    jump - 1,
                    output =>
                {
                    output.WriteByte(Move);
                    WriteTupleJoinOperand(output, body[jump - 1].Operands[0]);
                    WriteRegister(output, argument);
                }
                );
                replacements.Add(join, output =>
                {
                    WriteMove(output, x0, argument);
                    Copy(output, join);
                });
                if (reload >= 0)
                {
                    replacements.Add(reload, _ => { });
                }

                for (int i = join + 1; i <= join + 3; i++)
                    replacements.Add(i, _ => { });
            }

            // Independent match_fail exits follow the reverse order of
            // their unique failing edges. Preserve the case source line.
            int end = boundary;
            if (body[boundary].Definition.Opcode == FunctionInfo)
            {
                while (end > entry && body[end - 1].Definition.Opcode == Line)
                    end--;

                if (end <= entry || body[end - 1].Definition.Opcode != Label)
                    continue;

                end--;
            }

            int suffix = FindTrailingExceptionBlocks(body, entry, end);
            if (suffix <= entry || !EndsBeamBlock(body[suffix - 1].Definition.Opcode))
                continue;

            for (int i = suffix; i + 5 < end; i++)
            {
                if (body[i] is not { Definition.Opcode: Label, Operands: [_] }
                    || body[i + 1].Definition.Opcode != Line || body[i + 2].Definition.Opcode != BadMatch
                    || body[i + 3] is not { Definition.Opcode: Label, Operands: [var cold] }
                    || body[i + 4].Definition.Opcode != Line || body[i + 5].Definition.Opcode != CaseEnd
                    || !flow.HasOrderedCallFailureEdges(i, i + 3)
                    || !sources.TryGetValue((int)cold.Value, out var origin))
                    continue;

                int from = i;
                var position = origin.File is null ? origin with { File = defaultLineFile } : origin;
                replacements.Add(
                    from,
                    output =>
                {
                    Copy(output, from + 3);
                    output.WriteByte(Line);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, IndexLineLocation(position));
                    Copy(output, from + 5);
                    Copy(output, from);
                    Copy(output, from + 1);
                    Copy(output, from + 2);
                }
                );
                for (int index = from + 1; index <= from + 5; index++)
                    replacements.Add(index, _ => { });

                i += 5;
            }
        }

        if (replacements.Count == 0)
            return null;

        using var rewritten = new MemoryStream(code.Length);
        int copied = 0;
        foreach (var (index, emit) in replacements.OrderBy(change => change.Key))
        {
            rewritten.Write(code.Span[copied..body[index].Offset]);
            emit(rewritten);
            copied = body[index + 1].Offset;
        }

        rewritten.Write(code.Span[copied..]);

        return RebuildLineTable(rewritten.ToArray(), labelCount);

        void Copy(Stream output, int index) => output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);

        static void WriteMove(Stream output, BeamOperand source, BeamOperand destination)
        {
            output.WriteByte(Move);
            WriteRegister(output, source);
            WriteRegister(output, destination);
        }
    }

    private sealed partial class BeamProjectionFlow
    {
        internal bool HasBackEdgeInRange(int start, int end) =>
            Enumerable.Range(start + 1, end - start - 1).Any(index => predecessors[index].Any(source => source >= index && source < end));

        internal bool HasOrderedCallFailureEdges(int match, int choice) =>
            predecessors[match] is [int first] && predecessors[choice] is [int second]
            && first < second && second < match && body[first].Definition.Opcode == IsTaggedTuple
            && body[second].Definition.Opcode == SelectValue;
    }
}
