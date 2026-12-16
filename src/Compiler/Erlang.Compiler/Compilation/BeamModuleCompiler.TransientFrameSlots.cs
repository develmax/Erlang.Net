using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static byte[]? PromoteTransientFrameSlots(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<(int Start, int End, int Slot)> stackOperands
    )
    {
        var edits = new List<CodeEdit>();
        BeamProjectionFlow? flow = null;
        int operand = 0;
        int start = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int entry = start;
            start = end + 1;
            if (PlanTransientFrameSlot(body, entry, end) is not { } candidate)
            {
                continue;
            }

            var (slot, first, last, usedX, heaps) = candidate;
            int limit = Math.Min(BeamOperandParameters.MaximumRegister, usedX.Count + 2);
            IEnumerable<int> registers = heaps.Count == 0
                ? Enumerable.Range(0, limit)
                : [(int)body[heaps[0]].Operands[^1].Value];
            int register = registers.FirstOrDefault(
                x => x < BeamOperandParameters.MaximumRegister
                && !usedX.Contains(x)
                && (heaps.Count == 0 || x + 1 < BeamOperandParameters.MaximumRegister
                    && heaps.All(index => body[index].Operands[^1].Value == x))
                && (flow ??= new BeamProjectionFlow(body)).IsBranchTemporaryDead(
                    first,
                    new BeamOperand(BeamOperandParameters.X, x)
                ),
                -1
            );
            if (register < 0)
            {
                continue;
            }

            if (heaps.Count > 0)
            {
                CoalesceLastCheckedProjection(
                    body,
                    entry,
                    first,
                    register,
                    flow!,
                    edits
                );
            }

            int from = body[first].Offset;
            int to = body[last + 1].Offset;
            while (operand < stackOperands.Count && stackOperands[operand].Start < from)
            {
                operand++;
            }

            while (operand < stackOperands.Count && stackOperands[operand].Start < to)
            {
                var (at, after, oldSlot) = stackOperands[operand++];
                if (oldSlot == slot)
                {
                    edits.Add(new(
                        at,
                        after,
                        XRegisterTag,
                        register
                    ));
                }
            }

            foreach (int heap in heaps)
            {
                int next = body[heap + 1].Offset;
                edits.Add(new(
                    next - CompactRegisterCountWidth(register),
                    next,
                    BeamWire.UnsignedTag,
                    register + 1
                ));
            }
        }

        if (edits.Count == 0)
        {
            return null;
        }

        int copied = 0;
        using var output = new MemoryStream();
        foreach (var edit in edits.OrderBy(edit => edit.Start))
        {
            output.Write(code.Span[copied..edit.Start]);
            BeamCompactWriter.Write(output, edit.Tag, edit.Value);
            copied = edit.End;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static void CoalesceLastCheckedProjection(
        IReadOnlyList<BeamInstruction> body,
        int entry,
        int first,
        int register,
        BeamProjectionFlow flow,
        List<CodeEdit> edits
    )
    {
        // The outer projection can consume the final result register in place
        // only when neither failure needs its old value or the inner tuple.
        if (first - entry < 3 || body[first - 3] is not
            {
                Definition.Opcode: GetTupleElement,
                Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } outer, _,
                { Kind: BeamOperandParameters.X, TypeIndex: null } inner]
            }
            || outer.Value != register || inner.Value == register
            || body[first - 2] is not { Definition.Opcode: IsTuple, Operands: [_, var checkedTuple] }
            || body[first - 1] is not { Definition.Opcode: TestArity, Operands: [_, var checkedArity, var arity] }
            || body[first] is not { Definition.Opcode: GetTupleElement, Operands: [var tuple, _, _] }
            || checkedTuple != inner || checkedArity != inner || tuple != inner
            || !flow.IsBranchTemporaryDead(first, inner)
            || !flow.IsGuardTemporaryDeadOnFailure(first - 2, outer, preserveHeapRoots: true)
            || !flow.IsGuardTemporaryDeadOnFailure(first - 2, inner, preserveHeapRoots: true)
            || !flow.IsGuardTemporaryDeadOnFailure(first - 1, outer, preserveHeapRoots: true)
            || !flow.IsGuardTemporaryDeadOnFailure(first - 1, inner, preserveHeapRoots: true))
        {
            return;
        }

        int width = CompactRegisterCountWidth((int)inner.Value);
        ReplaceEndingAt(body[first - 2].Offset);
        ReplaceEndingAt(body[first - 1].Offset);
        ReplaceEndingAt(body[first].Offset - CompactRegisterCountWidth((int)arity.Value));
        ReplaceEndingAt(body[first].Offset + sizeof(byte) + width);

        void ReplaceEndingAt(int end)
        {
            edits.Add(new(
                end - width,
                end,
                XRegisterTag,
                register
            ));
        }
    }

    private static (int Slot, int First, int Last, HashSet<int> UsedX, List<int> Heaps)? PlanTransientFrameSlot(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end
    )
    {
        int frame = -1;
        bool ordinaryAllocation = false;
        bool executableLine = false;
        bool dynamicBeforeFirstCall = false;
        int highestSlot = -1;
        int first = -1;
        int last = -1;
        int firstCall = end;
        for (int index = start; index < end; index++)
        {
            BeamInstruction instruction = body[index];
            byte opcode = instruction.Definition.Opcode;
            executableLine |= instruction.Definition.Name == "executable_line";
            dynamicBeforeFirstCall |= firstCall == end
                && opcode is CallFun or CallFunTyped or DynamicApply or TailDynamicApply;
            if (opcode is TrimFrame or CatchEnter or TryEnter || instruction.Definition.Name == "debug_line")
            {
                return null;
            }

            if (opcode is Allocate or AllocateHeap)
            {
                if (frame >= 0)
                {
                    return null;
                }

                frame = (int)instruction.Operands[0].Value;
                ordinaryAllocation = opcode == Allocate;
            }
            else if (opcode is LocalCall or ExternalCall)
            {
                firstCall = Math.Min(firstCall, index);
            }

            if (opcode == InitYRegisters)
            {
                continue;
            }

            foreach (var operand in instruction.Operands)
            {
                if (operand.Kind == BeamOperandParameters.Y && operand.Value >= highestSlot)
                {
                    if (operand.Value > highestSlot)
                    {
                        highestSlot = (int)operand.Value;
                        first = index;
                    }

                    last = index;
                }
            }
        }

        if (highestSlot < 0 || highestSlot >= frame || firstCall == end)
        {
            return null;
        }

        bool beforeFirstCall = last < firstCall;
        if (first > firstCall || beforeFirstCall)
        {
            return PlanTransientSlotRange(
                body,
                highestSlot,
                first,
                last,
                beforeFirstCall
            );
        }

        // The highest slot crosses the first call. Consider lower projections
        // only in an ordinary frame, before any operation that can clobber them.
        if (!ordinaryAllocation || executableLine || dynamicBeforeFirstCall)
        {
            return null;
        }

        var lifetimes = new Dictionary<int, (int First, int Last)>();
        for (int index = start; index < end; index++)
        {
            if (body[index].Definition.Opcode == InitYRegisters)
            {
                continue;
            }

            foreach (BeamOperand operand in body[index].Operands)
            {
                if (operand.Kind == BeamOperandParameters.Y && operand.Value < highestSlot)
                {
                    int slot = (int)operand.Value;
                    int beginning = lifetimes.TryGetValue(slot, out var existing) ? existing.First : index;
                    lifetimes[slot] = (beginning, index);
                }
            }
        }

        foreach (var (slot, range) in lifetimes.OrderByDescending(entry => entry.Key))
        {
            if (range.Last < firstCall && body[range.First].Definition.Opcode == GetTupleElement
                && PlanTransientSlotRange(
                    body,
                    slot,
                    range.First,
                    range.Last,
                    beforeFirstCall: true
                ) is { } candidate)
            {
                return candidate;
            }
        }

        return null;
    }

    private static (int Slot, int First, int Last, HashSet<int> UsedX, List<int> Heaps)? PlanTransientSlotRange(
        IReadOnlyList<BeamInstruction> body,
        int slot,
        int first,
        int last,
        bool beforeFirstCall
    )
    {
        var usedX = new HashSet<int>();
        var heaps = new List<int>();
        for (int index = first; index <= last; index++)
        {
            BeamInstruction instruction = body[index];
            byte opcode = instruction.Definition.Opcode;
            if (opcode is not (Line or Move or GetTupleElement or GetHead or GetTail or GetList or PutList or PutTuple or TestHeap)
                && !IsEntryFramePredicate(opcode))
            {
                return null;
            }

            if (opcode == TestHeap)
            {
                if (beforeFirstCall)
                {
                    return null;
                }

                heaps.Add(index);
            }

            for (int position = 0; position < instruction.Operands.Count; position++)
            {
                BeamOperand operand = instruction.Operands[position];
                if (operand.Kind == BeamOperandParameters.X)
                {
                    // A constructor consumes its operands before writing the result.
                    // Keep every input occupied, including a separate read of the
                    // destination register. The caller proves it dead on failure.
                    // Leave a group of adjacent field loads feeding a cons
                    // intact for ScheduleCheckedPairListArguments. Promoting
                    // only its suffix would strand the first field across GC.
                    if (index == last && (opcode == PutTuple || opcode == PutList
                        && (first == 0 || body[first - 1].Definition.Opcode != GetTupleElement)
                        && (first + 1 >= last || body[first + 1].Definition.Opcode != GetTupleElement))
                        && position == StackWriteOperand(instruction)
                        && !beforeFirstCall && heaps.Count > 0
                        && body[first].Definition.Opcode == GetTupleElement)
                    {
                        continue;
                    }

                    usedX.Add((int)operand.Value);
                }
                else if (index == first && operand.Kind == BeamOperandParameters.Y && operand.Value == slot
                    && position != StackWriteOperand(instruction) && !(opcode == GetList && position == 2))
                {
                    // An earlier definition must not be required, including a read before a write.
                    return null;
                }
            }
        }

        return (slot, first, last, usedX, heaps);
    }
}
