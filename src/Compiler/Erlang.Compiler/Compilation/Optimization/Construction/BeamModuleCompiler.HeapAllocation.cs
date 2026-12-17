using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static byte[]? CombineConstructionHeapChecks(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        bool projectionsScheduled = false
    )
    {
        using var output = new MemoryStream();
        int copied = 0;
        for (int start = 0; start + 2 < body.Count; start++)
        {
            BeamInstruction first = body[start];
            if (first.Definition.Opcode is not (TestHeap or AllocateHeap)
                || ReadConstructionHeap(code, first) is not { } allocation)
            {
                continue;
            }

            // beam_ssa_codegen:need_heap_is keeps separate counts for
            // ordinary words, floating point values and function objects.
            var total = allocation.Need;
            bool constructed = false;
            List<int>? checks = null;
            for (int index = start + 1; index + 1 < body.Count; index++)
            {
                BeamInstruction instruction = body[index];
                byte opcode = instruction.Definition.Opcode;
                if (opcode is PutTuple or PutList or UpdateRecord or MakeFun)
                {
                    constructed = true;
                }
                else if (opcode == TestHeap && constructed && ReadConstructionHeap(code, instruction) is { } next
                    && total.TryAdd(next.Need) is { } combined)
                {
                    total = combined;
                    constructed = false;
                    (checks ??= []).Add(index);
                }
                else if (opcode is not (Move or Swap or Line or InitYRegisters)
                    && !(projectionsScheduled && opcode is GetTupleElement or GetHead or GetTail or GetList))
                {
                    break;
                }
            }

            if (checks is null)
            {
                continue;
            }

            // No instruction can collect or enter this sequence between the checks.
            // The initial X roots still suffice, and the constructors define the later values.
            output.Write(code.Span[copied..allocation.Start]);
            total.Write(output);
            copied = allocation.End;
            foreach (int redundant in checks)
            {
                output.Write(code.Span[copied..body[redundant].Offset]);
                copied = body[redundant + 1].Offset;
            }

            start = checks[^1];
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private readonly record struct ConstructionHeapNeed(int Words, int Floats, int Funs)
    {
        internal ConstructionHeapNeed? TryAdd(ConstructionHeapNeed other)
        {
            if (Words > int.MaxValue - other.Words || Floats > int.MaxValue - other.Floats
                || Funs > int.MaxValue - other.Funs)
            {
                return null;
            }

            return new(Words + other.Words, Floats + other.Floats, Funs + other.Funs);
        }

        internal void Write(MemoryStream output)
        {
            if (Floats == 0 && Funs == 0)
            {
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, Words);

                return;
            }

            BeamCompactWriter.Write(output, ExtendedTag, AllocationList);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, AllocationKinds);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, AllocationWords);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, Words);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, AllocationFloats);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, Floats);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, AllocationFuns);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, Funs);
        }
    }

    private static (int Start, int End, ConstructionHeapNeed Need)? ReadConstructionHeap(
        ReadOnlyMemory<byte> code,
        BeamInstruction instruction
    )
    {
        int offset = instruction.Offset + 1;
        var cursor = new BeamCursor(code[offset..]);
        if (instruction.Definition.Opcode == AllocateHeap)
        {
            _ = BeamCompactReader.Read(cursor);
        }

        int start = offset + cursor.Position;
        BeamCompactValue first = BeamCompactReader.Read(cursor);
        if (first.WireTag == BeamWire.UnsignedTag && first.Value > 0 && first.Value <= int.MaxValue)
        {
            return (start, offset + cursor.Position, new((int)first.Value, 0, 0));
        }

        // The emitter uses the canonical three-kind form of beam_asm.
        // Never discard an unrecognized allocation component.
        if (first.WireTag != ExtendedTag || first.Value != AllocationList || ReadUnsigned() != AllocationKinds
            || ReadUnsigned() != AllocationWords || ReadUnsigned() is not { } words
            || ReadUnsigned() != AllocationFloats || ReadUnsigned() is not { } floats
            || ReadUnsigned() != AllocationFuns || ReadUnsigned() is not { } funs)
        {
            return null;
        }

        return (start, offset + cursor.Position, new(words, floats, funs));

        int? ReadUnsigned()
        {
            var item = BeamCompactReader.Read(cursor);

            return item.WireTag == BeamWire.UnsignedTag && item.Value >= 0 && item.Value <= int.MaxValue
                ? (int)item.Value : null;
        }
    }

    private static (int Start, int End, int Words)? ReadHeapWords(ReadOnlyMemory<byte> code, BeamInstruction instruction)
    {
        int operandStart = instruction.Offset + 1;
        var cursor = new BeamCursor(code[operandStart..]);
        if (instruction.Definition.Opcode == AllocateHeap)
        {
            _ = BeamCompactReader.Read(cursor);
        }

        int start = operandStart + cursor.Position;
        BeamCompactValue operand = BeamCompactReader.Read(cursor);

        return operand.WireTag == BeamWire.UnsignedTag && operand.Value > 0 && operand.Value <= int.MaxValue
            ? (start, operandStart + cursor.Position, (int)operand.Value) : null;
    }

    private byte[]? ScheduleDictionaryHeapAllocation(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(BifOne)
            || !atoms.TryGetValue(ErlangModuleNames.Module, out int erlang)
            || !atoms.TryGetValue(AutoImportNames.Get, out int get)
            || !imports.TryGetValue((erlang, get, 1), out int import)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        int lookupImport = emittedImports?[import] ?? import;
        byte[]? combined = CombineStackAndHeapAllocationCore(
            code,
            decoded.Body,
            lookupImport,
            dictionaryOnly: true
        );
        if (combined is not null)
        {
            return DecodeLateAtomicProjectionSlots(combined, labelCount) is { Body: var updated }
                ? MoveDictionaryConstructionHeapChecks(combined, updated, lookupImport) ?? combined : combined;
        }

        return MoveDictionaryConstructionHeapChecks(code, decoded.Body, lookupImport);
    }

    private static byte[]? CombineStackAndHeapAllocation(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        int dictionaryLookupImport
    ) => CombineStackAndHeapAllocationCore(
        code,
        body,
        dictionaryLookupImport,
        dictionaryOnly: false
    );

    private static byte[]? CombineStackAndHeapAllocationCore(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        int dictionaryLookupImport,
        bool dictionaryOnly
    )
    {
        MemoryStream? output = null;
        BeamProjectionFlow? flow = null;
        int copied = 0;
        for (int start = 0; start + 2 < body.Count; start++)
        {
            if (body[start] is not { Definition.Opcode: Allocate, Operands: [var frame, var live] } allocation)
            {
                continue;
            }

            int end = start + 1;
            while (body[end].Definition.Opcode is Move or InitYRegisters)
            {
                end++;
            }

            if (end < body.Count && body[end].Definition.Opcode == GetTupleElement
                && ReadProjectedHeapCheck(
                    start,
                    end,
                    frame,
                    live
                ) is int projectedHeap)
            {
                // The source tuples stay reachable from the pre-allocation X
                // roots. The projections still initialize their Y homes in order.
                end = projectedHeap;
            }
            else if (frame.Value.Sign > 0
                && ReadDictionaryConstructionHeap(body, end, dictionaryLookupImport) is int lookupHeap
                && HasSavedAllocationInputs(
                    start,
                    end,
                    frame,
                    live
                ))
            {
                // The lookup cannot collect. Its result stays reachable through
                // the process dictionary until the post-allocation X0 definition.
                end = lookupHeap;
            }
            else if (dictionaryOnly)
            {
                continue;
            }

            if (end + 1 >= body.Count
                || body[end] is not { Definition.Opcode: TestHeap, Operands: [var heap, _] } heapCheck
                || heap.Kind != BeamOperandParameters.Unsigned || heap.Value.Sign <= 0)
            {
                continue;
            }

            output ??= new MemoryStream(code.Length);
            output.Write(code.Span[copied..allocation.Offset]);
            output.WriteByte(AllocateHeap);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, frame.Value);
            // The decoded total does not retain the split between words, floats and funs.
            int heapOperandEnd = body[end + 1].Offset - CompactRegisterCountWidth((int)heapCheck.Operands[^1].Value);
            output.Write(code.Span[(heapCheck.Offset + 1)..heapOperandEnd]);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, live.Value);
            output.Write(code.Span[body[start + 1].Offset..heapCheck.Offset]);
            copied = body[end + 1].Offset;
            start = end;
        }

        if (output is null)
        {
            return null;
        }

        using (output)
        {
            output.Write(code.Span[copied..]);

            return output.ToArray();
        }

        int? ReadProjectedHeapCheck(
            int allocation,
            int first,
            BeamOperand frame,
            BeamOperand live
        )
        {
            int next = first + 1;
            while (next < body.Count && body[next].Definition.Opcode == GetTupleElement)
            {
                next++;
            }

            int? heap = allocation > 0 && body[allocation - 1].Definition.Opcode == IsTaggedTuple
                ? ReadDictionaryConstructionHeap(body, next, dictionaryLookupImport) : null;
            if (heap is null && !dictionaryOnly && next + 1 < body.Count
                && body[next] is { Definition.Opcode: TestHeap, Operands: [_, { Value.IsZero: true }] }
                && body[next + 1].Definition.Opcode is PutTuple or PutList)
            {
                heap = next;
            }

            // A graph and projection proof are needed only for an admitted
            // heap boundary. Most projected branches end at another operation.
            if (heap is null || !HasSavedAllocationInputs(
                allocation,
                first,
                frame,
                live
            ))
            {
                return null;
            }

            var saved = new Dictionary<int, BeamOperand>();
            for (int index = allocation + 1; index < first; index++)
            {
                BeamInstruction instruction = body[index];
                if (instruction.Definition.Opcode == InitYRegisters)
                {
                    foreach (BeamOperand slot in instruction.Operands.Skip(1))
                    {
                        saved.Remove((int)slot.Value);
                    }
                }
                else
                {
                    saved[(int)instruction.Operands[1].Value] = instruction.Operands[0];
                }
            }

            var destinations = new HashSet<int>();
            for (int projection = first; projection < next; projection++)
            {
                if (body[projection] is not
                    {
                        Operands:
                        [
                            var source,
                        { Kind: BeamOperandParameters.Unsigned } field,
                        { Kind: BeamOperandParameters.Y } destination
                        ]
                    }
                    || destination.Value >= frame.Value || !destinations.Add((int)destination.Value))
                {
                    return null;
                }

                BeamOperand? tuple = source.Kind == BeamOperandParameters.Y
                    ? saved.GetValueOrDefault((int)source.Value) : source;
                if (tuple is not { Kind: BeamOperandParameters.X } || tuple.Value >= live.Value
                    || !(flow ??= new BeamProjectionFlow(body)).HasCheckedTupleField(allocation, tuple, field))
                {
                    return null;
                }

                saved.Remove((int)destination.Value);
            }

            return heap;
        }

        bool HasSavedAllocationInputs(
            int first,
            int afterMoves,
            BeamOperand frame,
            BeamOperand live
        ) =>
            body.Skip(first + 1).Take(afterMoves - first - 1).All(instruction =>
                instruction.Definition.Opcode == InitYRegisters || instruction is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X } input, { Kind: BeamOperandParameters.Y } slot]
                } && input.Value < live.Value && slot.Value < frame.Value);
    }

    private static int? ReadDictionaryConstructionHeap(
        IReadOnlyList<BeamInstruction> body,
        int lookup,
        int import
    )
    {
        if (import < 0 || lookup >= body.Count || !IsInfallibleDictionaryLookup(body[lookup], import))
        {
            return null;
        }

        int heap = lookup + 1;
        while (heap < body.Count && body[heap].Definition.Opcode == InitYRegisters)
        {
            heap++;
        }

        return heap + 1 < body.Count
            && body[heap] is { Definition.Opcode: TestHeap, Operands: [_, { Value.IsOne: true }] }
            && body[heap + 1].Definition.Opcode is PutTuple or PutList ? heap : null;
    }

    private static byte[]? MoveDictionaryConstructionHeapChecks(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        int import
    )
    {
        using var output = new MemoryStream();
        int copied = 0;
        for (int lookup = 0; lookup + 2 < body.Count; lookup++)
        {
            if (ReadDictionaryConstructionHeap(body, lookup, import) is not int heap)
            {
                continue;
            }

            int read = body[lookup].Offset;
            int afterRead = body[lookup + 1].Offset;
            int reservation = body[heap].Offset;
            int end = body[heap + 1].Offset;
            output.Write(code.Span[copied..read]);
            // Apply the stack clears before collecting. The atom key does not
            // read those slots, and the process dictionary still owns the result.
            output.Write(code.Span[afterRead..reservation]);
            WriteHeapRoots(
                output,
                code,
                reservation,
                end,
                1,
                0
            );
            output.Write(code.Span[read..afterRead]);
            copied = end;
            lookup = heap;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }
}
