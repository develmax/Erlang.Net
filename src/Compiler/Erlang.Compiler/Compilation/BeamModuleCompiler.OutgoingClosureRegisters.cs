using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? SchedulePostCallClosureArguments(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(MakeFun)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        var entries = new HashSet<int>();
        BeamProjectionFlow? flow = null;
        int copied = 0;
        int start = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int entry = start;
            start = end + 1;
            if (entry >= end || body[entry] is not { Definition.Opcode: Label, Operands: [var label] }
                || !HasUnprotectedCallKillSchedule(body, entry))
            {
                continue;
            }

            for (int heap = entry + 2; heap + 3 < end; heap++)
            {
                if (body[heap] is not { Definition.Opcode: TestHeap, Operands: [_, { Value.IsZero: true }] }
                    || body[heap + 1] is not
                    {
                        Definition.Opcode: MakeFun,
                        Operands: [var lambda, { Kind: BeamOperandParameters.Y, TypeIndex: null } closure, { Value.IsZero: true }]
                    })
                {
                    continue;
                }

                int first = heap;
                while (first > entry && body[first - 1].Definition.Opcode == Move)
                {
                    first--;
                }

                if (first == heap || first <= entry || body[first - 1].Definition.Opcode is not (LocalCall or ExternalCall))
                {
                    continue;
                }

                int after = heap + 2;
                while (after < end && body[after].Definition.Opcode == Move)
                {
                    after++;
                }

                int call = after;
                while (call < end && body[call].Definition.Opcode == Line)
                {
                    call++;
                }

                if (call >= end || body[call].Definition.Opcode is not
                    (LocalCall or ExternalCall or TailLocalCallWithFrame or TailExternalCallWithFrame)
                    || !TryScheduleClosureArguments(
                        body,
                        first,
                        heap,
                        after,
                        call,
                        entry,
                        end,
                        closure,
                        flow ??= new BeamProjectionFlow(body),
                        out var copies
                    ))
                {
                    continue;
                }

                // The previous call established an initialized frame. Keep its
                // result as the sole X root until the empty closure is built.
                int prior = first - 2;
                while (prior > entry && body[prior].Definition.Opcode == Line)
                {
                    prior--;
                }

                // An earlier result saved just before this call may be
                // overwritten by its successor before any path reads it.
                if (prior > entry && body[prior].Offset >= copied
                    && body[prior - 1].Definition.Opcode is LocalCall or ExternalCall
                    && body[prior] is
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.X, Value.IsZero: true },
                        { Kind: BeamOperandParameters.Y, TypeIndex: null } slot]
                    }
                    && flow.IsDeferredSlotDeadAfterUse(
                        prior,
                        entry,
                        end,
                        slot
                    ))
                {
                    output.Write(code.Span[copied..body[prior].Offset]);
                    copied = body[prior + 1].Offset;
                }

                output.Write(code.Span[copied..body[first].Offset]);
                WriteHeapRoots(
                    output,
                    code,
                    body[heap].Offset,
                    body[heap + 1].Offset,
                    0,
                    1
                );
                output.WriteByte(MakeFun);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, lambda.Value);
                BeamCompactWriter.Write(output, XRegisterTag, 1);
                output.WriteByte(ExtendedListOperand);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 0);
                output.Write(copies);
                copied = body[after].Offset;
                entries.Add((int)label.Value);
                heap = call;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);
        byte[] scheduled = output.ToArray();
        if (DecodeLateAtomicProjectionSlots(scheduled, labelCount) is not { } decoded)
        {
            return null;
        }

        return RewriteDisjointFrames(
            scheduled,
            decoded.Body,
            decoded.StackOperands,
            atomicOnly: false,
            entriesToCompact: entries
        ) ?? scheduled;
    }

    private static bool TryScheduleClosureArguments(
        IReadOnlyList<BeamInstruction> body,
        int first,
        int heap,
        int after,
        int call,
        int entry,
        int end,
        BeamOperand closure,
        BeamProjectionFlow flow,
        out byte[] copies
    )
    {
        copies = [];
        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        var x1 = new BeamOperand(BeamOperandParameters.X, 1);
        var values = new Dictionary<BeamOperand, BeamOperand> { [x0] = x0 };
        if (!Propagate(first, heap))
        {
            return false;
        }

        // test_heap with Live=0 kills every incoming X value. Only copies
        // saved in the frame may be used by the original argument setup.
        foreach (var register in values.Keys.Where(key => key.Kind == BeamOperandParameters.X).ToArray())
        {
            values.Remove(register);
        }

        values[closure] = x1;
        if (!Propagate(heap + 2, after) || !values.TryGetValue(x0, out var function) || function != x1)
        {
            return false;
        }

        int arity = (int)body[call].Operands[0].Value;
        if (arity < 2 || arity > values.Count)
        {
            return false;
        }

        using var moves = new MemoryStream();
        foreach (var (target, value) in values)
        {
            if (target.Kind != BeamOperandParameters.Y || flow.IsDeferredSlotDeadAfterUse(
                call,
                entry,
                end,
                target
            ))
            {
                continue;
            }

            if (value != x0)
            {
                return false;
            }

            WriteCopy(x0, target);
        }

        // Walk the outgoing dependency chain before replacing X0 or X1.
        // A two-register cycle becomes swap as in beam_ssa_codegen.
        bool usesResult = false;
        for (int index = arity - 1; index > 0; index--)
        {
            var target = new BeamOperand(BeamOperandParameters.X, index);
            if (!values.TryGetValue(target, out var value))
            {
                return false;
            }

            if (value == x0)
            {
                usesResult = true;
            }

            if (index == 1)
            {
                if (!usesResult)
                {
                    return false;
                }

                if (value == x0)
                {
                    WriteCallArgumentCycle(moves, [0, 1]);
                    break;
                }

                WriteCopy(x1, x0);
                if (value == x1)
                {
                    break;
                }
            }

            WriteCopy(value, target);
        }

        copies = moves.ToArray();

        return true;

        bool Propagate(int begin, int limit)
        {
            for (int index = begin; index < limit; index++)
            {
                if (body[index].Operands is not [{ TypeIndex: null } source,
                    { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } target])
                {
                    return false;
                }

                if (IsNonRegisterValue(source))
                {
                    values[target] = source;
                }
                else if (values.TryGetValue(source, out var value))
                {
                    values[target] = value;
                }
                else
                {
                    return false;
                }
            }

            return true;
        }

        void WriteCopy(BeamOperand source, BeamOperand target)
        {
            moves.WriteByte(Move);
            WriteTupleJoinOperand(moves, source);
            WriteRegister(moves, target);
        }
    }

    private byte[]? ForwardOutgoingClosureRegisters(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(MakeFun)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int make = 0; make + 2 < body.Count; make++)
        {
            if (body[make] is not
                {
                    Definition.Opcode: MakeFun,
                    Operands: [_, { Kind: BeamOperandParameters.X, TypeIndex: null } temporary, ..]
                }
                || ReadOutgoingClosureCopy(body, make, temporary) is not { } copy)
            {
                continue;
            }

            // make_fun3 reads the complete capture vector before writing its
            // destination. The call's register can therefore also be a capture.
            int firstOperand = body[make].Offset + 1;
            var cursor = new BeamCursor(code[firstOperand..]);
            _ = BeamCompactReader.Read(cursor);
            int destination = firstOperand + cursor.Position;
            _ = BeamCompactReader.Read(cursor);
            output.Write(code.Span[copied..destination]);
            WriteRegister(output, body[copy].Operands[1]);
            output.Write(code.Span[(firstOperand + cursor.Position)..body[copy].Offset]);
            copied = body[copy + 1].Offset;
            make = copy;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static int? ReadOutgoingClosureCopy(
        IReadOnlyList<BeamInstruction> body,
        int make,
        BeamOperand temporary
    )
    {
        for (int copy = make + 1; copy < body.Count; copy++)
        {
            if (body[copy] is not
                {
                    Definition.Opcode: Move,
                    Operands: [var source, { Kind: BeamOperandParameters.X, TypeIndex: null } outgoing]
                } || source != temporary)
            {
                if (!IsClosureArgumentSetup(body[copy]) || ReadsOrWrites(body[copy], temporary))
                {
                    return null;
                }

                continue;
            }

            if (outgoing == temporary)
            {
                return null;
            }

            for (int index = make + 1; index < copy; index++)
            {
                if (ReadsOrWrites(body[index], outgoing))
                {
                    return null;
                }
            }

            return IsClosureTemporaryDeadBeforeCall(
                body,
                copy + 1,
                temporary,
                outgoing
            ) ? copy : null;
        }

        return null;
    }

    private static bool IsClosureTemporaryDeadBeforeCall(
        IReadOnlyList<BeamInstruction> body,
        int start,
        BeamOperand temporary,
        BeamOperand outgoing
    )
    {
        bool overwritten = false;
        for (int index = start; index < body.Count; index++)
        {
            var instruction = body[index];
            if (instruction.Definition.Opcode is LocalCall or ExternalCall
                or TailLocalCall or TailExternalCall or TailLocalCallWithFrame or TailExternalCallWithFrame)
            {
                var arity = instruction.Operands[0].Value;

                return outgoing.Value < arity && (overwritten || temporary.Value >= arity);
            }

            if (!IsClosureArgumentSetup(instruction))
            {
                return false;
            }

            if (instruction.Definition.Opcode == Move)
            {
                var source = instruction.Operands[0];
                var destination = instruction.Operands[1];
                if (SameProjectionRegister(destination, outgoing)
                    || !overwritten && SameProjectionRegister(source, temporary))
                {
                    return false;
                }

                overwritten |= SameProjectionRegister(destination, temporary);
            }
        }

        return false;
    }

    private static bool ReadsOrWrites(BeamInstruction instruction, BeamOperand register) =>
        instruction.Definition.Opcode == Move
        && instruction.Operands.Any(operand => SameProjectionRegister(operand, register));

    private static bool IsClosureArgumentSetup(BeamInstruction instruction) =>
        instruction.Definition.Opcode is Line or InitYRegisters or TrimFrame
        || instruction is
        {
            Definition.Opcode: Move,
            Operands: [_, { Kind: BeamOperandParameters.X, TypeIndex: null }]
        };
}
