using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? OrderRetainedCheckedEntryFrameSlots(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(IsTaggedTuple) && !code.Span.Contains(GetList)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, stackOperands) = decoded;
        using var output = new MemoryStream();
        int copied = 0;
        for (int info = 0; info + 8 < body.Count; info++)
        {
            if (body[info] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, var arguments] }
                || arguments.Value < 2 || arguments.Value >= BeamOperandParameters.MaximumRegister
                || (ReadListProjectionFrame(body, info, (int)arguments.Value)
                    ?? ReadRetainedCheckedEntryFrame(body, info, (int)arguments.Value)) is not { } layout)
            {
                continue;
            }

            var (frame, end, registers, slots, fromList) = layout;
            int width = slots.Length;
            int saveEnd = frame + 1 + width;
            output.Write(code.Span[copied..body[frame + 1].Offset]);
            for (int slot = 0; slot < width; slot++)
            {
                output.WriteByte(Move);
                BeamCompactWriter.Write(output, XRegisterTag, registers[slot]);
                BeamCompactWriter.Write(output, YRegisterTag, slot);
            }

            copied = body[saveEnd].Offset;
            int operand = FirstStackOperandAtOrAfter(stackOperands, copied);
            for (int index = saveEnd; index < end; index++)
            {
                var instruction = body[index];
                int limit = body[index + 1].Offset;
                if (fromList && Reload(instruction))
                {
                    int next = index + 1;
                    while (next < end && Reload(body[next]))
                    {
                        next++;
                    }

                    // These independent Y-to-X copies feed a tail call. Keep
                    // any overwritten destinations in their original order.
                    if (next < end && body[next].Definition.Opcode == TailLocalCallWithFrame)
                    {
                        var moves = body.Skip(index).Take(next - index).ToArray();
                        if (moves.Select(move => move.Operands[1].Value).Distinct().Count() == moves.Length)
                        {
                            output.Write(code.Span[copied..instruction.Offset]);
                            foreach (var move in moves.OrderByDescending(move => move.Operands[1].Value))
                            {
                                output.WriteByte(Move);
                                BeamCompactWriter.Write(output, YRegisterTag, Reverse((int)move.Operands[0].Value));
                                BeamCompactWriter.Write(output, XRegisterTag, (int)move.Operands[1].Value);
                            }

                            copied = body[next].Offset;
                            operand = FirstStackOperandAtOrAfter(stackOperands, copied);
                            index = next - 1;
                            continue;
                        }
                    }
                }

                if (instruction.Definition.Opcode == InitYRegisters)
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    WriteFrameInitialization(
                        output,
                        instruction.Operands.Skip(1).Select(slot => Reverse((int)slot.Value)).Order().ToArray()
                    );
                    copied = limit;
                    operand = FirstStackOperandAtOrAfter(stackOperands, copied);
                    continue;
                }

                while (operand < stackOperands.Count && stackOperands[operand].Start < limit)
                {
                    var (from, to, slot) = stackOperands[operand++];
                    output.Write(code.Span[copied..from]);
                    BeamCompactWriter.Write(output, YRegisterTag, Reverse(slot));
                    copied = to;
                }
            }

            info = end - 1;

            int Reverse(int slot) => slots[slot];

            static bool Reload(BeamInstruction instruction) => instruction is
            {
                Definition.Opcode: Move,
                Operands: [{ Kind: BeamOperandParameters.Y, TypeIndex: null }, { Kind: BeamOperandParameters.X, TypeIndex: null }]
            };
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private sealed record ReservedEntryFrame(
        int Frame,
        int End,
        int[] Registers,
        int[] Slots,
        bool FromList
    );

    private static ReservedEntryFrame? ReadListProjectionFrame(
        IReadOnlyList<BeamInstruction> body, int info, int arity)
    {
        int frame = info + 6;
        if (body[info + 1] is not { Definition.Opcode: Label, Operands: [var entry] }
            || body[info + 2] is not { Definition.Opcode: IsNonemptyList, Operands: [_, var list] }
            || list != new BeamOperand(BeamOperandParameters.X, 0)
            || body[info + 3] is not { Definition.Opcode: GetList, Operands: [var input, var head, var tail] }
            || input != list || head != new BeamOperand(BeamOperandParameters.X, arity)
            || tail != new BeamOperand(BeamOperandParameters.X, arity + 1)
            || body[info + 4] is not { Definition.Opcode: IsTuple, Operands: [_, var tested] } || tested != head
            || body[info + 5] is not { Definition.Opcode: TestArity, Operands: [_, var tuple, _] } || tuple != head
            || body[frame] is not { Definition.Opcode: Allocate, Operands: [var count, var live] }
            || count.Value < 2 || count.Value > arity + 1 || live.Value != arity + 2)
        {
            return null;
        }

        int width = (int)count.Value;
        int after = frame + width + 1;
        if (after >= body.Count || body[after] is not { Definition.Opcode: GetTupleElement, Operands: [var source, _, _] }
            || source != head)
        {
            return null;
        }

        var saved = new Dictionary<int, int>();
        var destinations = new HashSet<int>();
        for (int index = frame + 1; index < after; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move, Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } x,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } y]
                }
                || x.Value < 1 || x.Value >= live.Value || y.Value < 0 || y.Value >= width
                || !destinations.Add((int)y.Value) || !saved.TryAdd((int)x.Value, (int)y.Value))
            {
                return null;
            }
        }

        int end = after;
        bool recursive = false;
        while (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
        {
            if (body[end].Definition.Opcode is Allocate or AllocateHeap or TrimFrame or TryEnter or CatchEnter
                || body[end].Definition.Name is "debug_line" or "executable_line")
            {
                return null;
            }

            recursive |= body[end] is { Definition.Opcode: TailLocalCallWithFrame, Operands: [_, var target, _] }
                && target.Value == entry.Value;
            end++;
        }

        if (!recursive || !saved.ContainsKey(arity + 1)
            || ReadDisjointFrameOwnership(
                body,
                info + 1,
                end,
                trackSiblingTrimEpochs: true
            ) is not { } ownership
            || ownership.Uses.Count != 1 || !ownership.Uses.TryGetValue(frame, out var uses) || uses.Any(slot => !slot))
        {
            return null;
        }

        // reserve_yregs handles surviving parameters before the fresh list
        // tail and the retained head. turn_yregs reverses the physical slots.
        int[] registers = saved.Keys.OrderByDescending(x => x == arity ? arity + 2 : x).ToArray();
        var slots = new int[width];
        for (int index = 0; index < width; index++)
        {
            slots[saved[registers[index]]] = index;
        }

        return new(
            frame,
            end,
            registers,
            slots,
            true
        );
    }

    private static ReservedEntryFrame? ReadRetainedCheckedEntryFrame(
        IReadOnlyList<BeamInstruction> body,
        int info,
        int arguments
    )
    {
        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        var projected = new BeamOperand(BeamOperandParameters.X, arguments);
        int frame = info + 6;
        if (body[info + 1].Definition.Opcode != Label
            || body[info + 2] is not { Definition.Opcode: IsTaggedTuple, Operands: [var reject, var input, var arity, _] }
            || input != x0 || body[info + 3] is not
            {
                Definition.Opcode: GetTupleElement, Operands: [var tuple, var field, var name]
            } || tuple != x0 || name != projected || field.Value >= arity.Value
            || body[info + 4] is not
            {
                Definition.Opcode: GetTupleElement, Operands: [var otherTuple, var testField, var tested]
            } || otherTuple != x0 || testField.Value >= arity.Value || testField == field
            || tested != x0 && tested != new BeamOperand(BeamOperandParameters.X, arguments + 1)
            || body[info + 5] is not
            {
                Definition.Opcode: ExactEqualTest, Operands: [var retry, var compared, { Kind: BeamOperandParameters.Integer }]
            } || compared != tested || retry == reject
            || body[frame] is not { Definition.Opcode: Allocate, Operands: [var slots, var live] }
            || live.Value != arguments + 1)
        {
            return null;
        }

        int firstRegister = tested == x0 ? 1 : 0;
        int width = arguments + 1 - firstRegister;
        if (slots.Value != width || frame + width + 2 >= body.Count)
        {
            return null;
        }

        // The only derived value saved here comes after the original
        // argument identities. OTP reserves that interval after the
        // copied arguments, then turn_yregs reverses the physical slots.
        for (int slot = 0; slot < width; slot++)
        {
            if (!IsMove(frame + 1 + slot,
                new(BeamOperandParameters.X, firstRegister + slot),
                new(BeamOperandParameters.Y, slot)))
            {
                return null;
            }
        }

        int end = frame + width + 1;
        while (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
        {
            end++;
        }

        int setup = frame + width + 1;
        int firstCall = SkipLines(setup + 1, end);
        if (!IsMove(setup, projected, x0) || firstCall >= end || !IsReturningCall(firstCall, 1)
            || !HasRetainedOutgoingCall(firstCall + 1, end, width)
            || ReadDisjointFrameOwnership(
                body,
                info + 1,
                end,
                trackSiblingTrimEpochs: true
            ) is not { } ownership
            || ownership.Uses.Count != 1 || !ownership.Uses.TryGetValue(frame, out bool[]? used) || used.Any(slot => !slot))
        {
            return null;
        }

        var reversedSlots = Enumerable.Range(0, width).Reverse().ToArray();

        return new(
            frame,
            end,
            reversedSlots.Select(slot => firstRegister + slot).ToArray(),
            reversedSlots,
            false
        );

        bool IsMove(int index, BeamOperand source, BeamOperand destination) =>
            body[index] is { Definition.Opcode: Move, Operands: [var input, var target] }
            && input == source && target == destination;

        bool IsReturningCall(int index, int count) => body[index] is
        { Definition.Opcode: LocalCall or ExternalCall, Operands: [var passed, _] } && passed.Value == count;

        int SkipLines(int index, int limit)
        {
            while (index < limit && body[index].Definition.Opcode == Line)
            {
                index++;
            }

            return index;
        }

        bool HasRetainedOutgoingCall(int start, int limit, int frameSize)
        {
            var x1 = new BeamOperand(BeamOperandParameters.X, 1);
            var x2 = new BeamOperand(BeamOperandParameters.X, 2);
            bool pair = start + 1 < limit
                && body[start] is { Definition.Opcode: TestHeap, Operands: [_, { Value.IsOne: true }] }
                && body[start + 1] is { Definition.Opcode: PutTuple, Operands: [var target, _, _, _] }
                && target == x1;
            int move = start + (pair ? 2 : 0);
            if (move + (pair ? 4 : 3) >= limit || body[move] is not
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.Y, TypeIndex: null } expired, var outgoing]
                } || expired.Value >= frameSize || outgoing != (pair ? x2 : x1) || !IsMove(move + 1, x0, expired))
            {
                return false;
            }

            int after;
            if (pair)
            {
                if (!IsMove(move + 2, x1, x0) || !IsMove(move + 3, x2, x1))
                {
                    return false;
                }

                after = move + 4;
                if (body[after].Definition.Opcode == InitYRegisters)
                {
                    after++;
                }
            }
            else
            {
                if (body[move + 2] is not
                    { Definition.Opcode: Swap, Operands: [var left, var right] } || left != x0 || right != x1)
                {
                    return false;
                }

                after = move + 3;
            }

            int call = SkipLines(after, limit);

            return call + 1 < limit && IsReturningCall(call, 2)
                && body[call + 1].Definition.Opcode is ExactEqualTest or SelectValue;
        }
    }
}
