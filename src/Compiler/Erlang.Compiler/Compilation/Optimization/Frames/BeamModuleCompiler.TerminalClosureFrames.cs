using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? FoldTerminalClosureFrames(ReadOnlyMemory<byte> code, int labelCount, bool retiredCaptureOnly = false)
    {
        if (ModuleOptimizationDisabled || !code.Span.Contains(MakeFun))
        {
            return null;
        }

        IReadOnlyList<BeamInstruction> body;
        try
        {
            var header = new BeamCodeHeader(
                BeamWire.FormatVersion,
                highestOpcode,
                labelCount,
                exports.Count + locals.Count,
                code
            );
            body = BeamInstructionReader.Read(header, atoms.Count + 1, literalBytes.Count);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 2; index + 3 < body.Count; index++)
        {
            BeamInstruction allocate = body[index];
            if (!retiredCaptureOnly && allocate.Definition.Opcode == AllocateHeap
                && PlanTerminalClosureGroup(
                    code,
                    body,
                    index,
                    out int end
                ) is { } group)
            {
                output.Write(code.Span[copied..allocate.Offset]);
                output.Write(group);
                copied = body[end + 1].Offset;
                index = end;
                continue;
            }

            if (allocate is not { Definition.Opcode: AllocateHeap, Operands: [var frame, _, var live] }
                || frame.Value > 1)
            {
                continue;
            }

            // need_frame examines individual blocks. A straight-line
            // allocation through a matching tail release has no intervening
            // edge, handler or X clobber, even after a failed entry guard.
            int closureIndex = index + 1;
            BeamOperand? preserved = null;
            if (body[closureIndex] is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } input,
                    { Kind: BeamOperandParameters.Y, Value.IsZero: true, TypeIndex: null }]
                }
                && frame.Value.IsOne && input.Value < live.Value)
            {
                preserved = input;
                closureIndex++;
            }

            BeamInstruction closure = body[closureIndex];
            var slot = new BeamOperand(BeamOperandParameters.Y, 0);
            if (closure.Definition.Opcode != MakeFun
                || closure.Operands.Skip(3).Any(operand => !(operand == slot && preserved is not null)
                    && (operand.Kind != BeamOperandParameters.X || operand.TypeIndex is not null || operand.Value >= live.Value)))
            {
                continue;
            }

            BeamOperand original = closure.Operands[1];
            BeamOperand destination = original;
            int next = closureIndex + 1;
            bool swap = false;
            int nextArgument = (int)live.Value + 1;
            // A saved argument consumed in the first free X register can
            // trade places with the closure. Literal arguments emitted in
            // between cannot read either register or trigger collection.
            if (preserved is not null && preserved != original && body[next] is
                {
                    Definition.Opcode: Move, Operands: [var from, var restored]
                } && from == slot && restored == preserved)
            {
                // The input survives make_fun3. Its save and reload cancel,
                // including any use of the same saved value as a capture.
                next++;
            }
            else if (frame.Value.IsOne && preserved == original && SsaTypeInferenceEnabled
                && body[next] is
                {
                    Definition.Opcode: Move, Operands: [
                    { Kind: BeamOperandParameters.Y, Value.IsZero: true, TypeIndex: null },
                    { Kind: BeamOperandParameters.X, TypeIndex: null } saved]
                } && (saved.Value == live.Value || saved.Value < preserved.Value
                    && body[closureIndex].Operands.Skip(3).Contains(saved)))
            {
                swap = true;
                destination = saved;
                nextArgument = (int)BigInteger.Max(saved.Value, original.Value) + 1;
                next++;
            }
            else if (frame.Value.IsOne)
            {
                if ((preserved is null && original is not
                    { Kind: BeamOperandParameters.Y, Value.IsZero: true, TypeIndex: null })
                    || (preserved is not null && original != preserved)
                    || body[next] is not
                    {
                        Definition.Opcode: Move,
                        Operands: [var source, { Kind: BeamOperandParameters.X, TypeIndex: null } argument]
                    }
                    || source != original || argument == preserved)
                {
                    continue;
                }

                destination = argument;
                next++;
                if (preserved is not null)
                {
                    if (next >= body.Count || body[next] is not
                        {
                            Definition.Opcode: Move,
                            Operands: [{ Kind: BeamOperandParameters.Y, Value.IsZero: true, TypeIndex: null }, var restore]
                        }
                        || restore != preserved)
                    {
                        continue;
                    }

                    next++;
                }
            }

            if (retiredCaptureOnly && (!swap || destination.Value >= original.Value
                || !closure.Operands.Skip(3).Contains(destination)))
            {
                continue;
            }

            int lines = next;
            while (swap && lines < body.Count && body[lines] is
                {
                    Definition.Opcode: Move, Operands: [
                    {
                        Kind: BeamOperandParameters.Integer or BeamOperandParameters.Atom
                            or BeamOperandParameters.LiteralValue or BeamOperandParameters.Nil
                    },
                    { Kind: BeamOperandParameters.X, TypeIndex: null } constant]
                } && constant.Value == nextArgument)
            {
                nextArgument++;
                lines++;
            }

            int callIndex = lines;
            while (callIndex < body.Count && body[callIndex].Definition.Opcode == Line)
            {
                callIndex++;
            }

            if (callIndex + 1 >= body.Count
                || body[callIndex] is not
                {
                    Definition.Opcode: TailLocalCallWithFrame or TailExternalCallWithFrame,
                    Operands: [var outgoing, var target, var released]
                }
                || released.Value != frame.Value
                || destination is not { Kind: BeamOperandParameters.X, TypeIndex: null }
                || destination.Value >= outgoing.Value || destination.Value > live.Value
                || (swap ? outgoing.Value != nextArgument : outgoing.Value > BigInteger.Max(live.Value, destination.Value + 1))
                || swap && original.Value >= outgoing.Value
                || (body[callIndex].Definition.Opcode == TailExternalCallWithFrame
                    && !AllowsUnframedTerminalClosureCall((int)target.Value)))
            {
                continue;
            }

            // A closure reads its capture operands before overwriting its destination.
            var allocation = new BeamCursor(code[(allocate.Offset + 1)..body[index + 1].Offset]);
            _ = BeamCompactReader.Read(allocation);
            var closureOperands = new BeamCursor(code[(closure.Offset + 1)..body[closureIndex + 1].Offset]);
            _ = BeamCompactReader.Read(closureOperands);
            int destinationStart = closure.Offset + 1 + closureOperands.Position;
            _ = BeamCompactReader.Read(closureOperands);
            BeamInstruction call = body[callIndex];
            var arguments = new BeamCursor(code[(call.Offset + 1)..body[callIndex + 1].Offset]);
            _ = BeamCompactReader.Read(arguments);
            _ = BeamCompactReader.Read(arguments);

            output.Write(code.Span[copied..allocate.Offset]);
            output.WriteByte(TestHeap);
            output.Write(code.Span[(allocate.Offset + 1 + allocation.Position)..body[index + 1].Offset]);
            output.Write(code.Span[closure.Offset..destinationStart]);
            BeamCompactWriter.Write(output, XRegisterTag, destination.Value);
            if (preserved is not null && closure.Operands.Skip(3).Contains(slot))
            {
                output.WriteByte(ExtendedListOperand);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, closure.Operands.Count - 3);
                foreach (var capture in closure.Operands.Skip(3))
                {
                    WriteRegister(output, capture == slot ? preserved : capture);
                }
            }
            else
            {
                output.Write(code.Span[(closure.Offset + 1 + closureOperands.Position)..body[closureIndex + 1].Offset]);
            }

            output.Write(code.Span[body[next].Offset..body[lines].Offset]);
            if (swap)
            {
                highestOpcode = Math.Max(highestOpcode, Swap);
                WriteCallArgumentCycle(output, [(int)original.Value, (int)destination.Value]);
            }

            output.Write(code.Span[body[lines].Offset..call.Offset]);
            output.WriteByte(call.Definition.Opcode == TailLocalCallWithFrame ? TailLocalCall : TailExternalCall);
            output.Write(code.Span[(call.Offset + 1)..(call.Offset + 1 + arguments.Position)]);
            copied = body[callIndex + 1].Offset;
            index = callIndex;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    // Consecutive constructors form one heap reservation in beam_ssa_codegen.
    // Recover the individual value versions before allocating their X registers.
    private byte[]? PlanTerminalClosureGroup(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        int start,
        out int end
    )
    {
        end = start;
        if (body[start].Operands is not [var frame, _, var live] || live.Value >= FirstReservedXRegister
            || !SsaTypeInferenceEnabled)
        {
            return null;
        }

        int first = start + 1;
        while (first < body.Count && body[first].Definition.Opcode is InitYRegisters or Move)
        {
            first++;
        }

        if (first >= body.Count || body[first].Definition.Opcode != MakeFun)
        {
            return null;
        }

        var values = new Dictionary<BeamOperand, int>();
        var lastUse = new List<int>();
        for (int x = 0; x < live.Value; x++)
        {
            values.Add(new BeamOperand(BeamOperandParameters.X, x), x);
            lastUse.Add(-1);
        }

        int words = 0;
        int functions = 0;
        var operations = new List<(BeamInstruction Op, int[] Inputs)>();
        int cursor = start + 1;
        for (; cursor < body.Count; cursor++)
        {
            var op = body[cursor];
            if (op.Definition.Opcode is Line or TailLocalCallWithFrame or TailExternalCallWithFrame)
            {
                break;
            }

            if (op.Definition.Opcode == TestHeap)
            {
                continue;
            }

            if (op.Definition.Opcode == InitYRegisters)
            {
                foreach (var operand in op.Operands)
                {
                    values.Remove(operand);
                }
                continue;
            }

            if (op is { Definition.Opcode: Move, Operands: [var from, var to] })
            {
                if (from.Kind is BeamOperandParameters.Atom or BeamOperandParameters.Integer
                    or BeamOperandParameters.LiteralValue or BeamOperandParameters.Nil)
                {
                    // Preserve the original encoding of a final literal move.
                    values[to] = -cursor;
                }
                else if (values.TryGetValue(from, out int source))
                {
                    values[to] = source;
                }
                else
                {
                    return null;
                }

                continue;
            }

            BeamOperand destination;
            BeamOperand[] operands;
            if (op.Definition.Opcode == MakeFun)
            {
                destination = op.Operands[1];
                operands = op.Operands.Skip(3).ToArray();
                words += operands.Length;
                functions++;
            }
            else if (op is { Definition.Opcode: PutList, Operands: [var head, var tail, var list] })
            {
                destination = list;
                operands = tail.Kind == BeamOperandParameters.Nil ? [head] : [head, tail];
                words += ConsHeapWords;
            }
            else
            {
                // A call, handler, branch, label or other effect ends this proof.
                return null;
            }

            var reads = new int[operands.Length];
            for (int i = 0; i < operands.Length; i++)
            {
                if (!values.TryGetValue(operands[i], out int input) || input < 0)
                {
                    return null;
                }

                reads[i] = input;
                lastUse[input] = operations.Count;
            }

            values[destination] = lastUse.Count;
            lastUse.Add(-1);
            operations.Add((op, reads));
        }

        int lines = cursor;
        while (cursor < body.Count && body[cursor].Definition.Opcode == Line)
        {
            cursor++;
        }

        if (functions < 2 || cursor + 1 >= body.Count || body[cursor] is not
            {
                Definition.Opcode: TailLocalCallWithFrame or TailExternalCallWithFrame,
                Operands: [var count, var target, var released]
            }
            || frame != released || count.Value > BeamWire.MaximumArity
            || body[cursor].Definition.Opcode == TailExternalCallWithFrame && !AllowsUnframedTerminalClosureCall((int)target.Value))
        {
            return null;
        }

        var arguments = new int[(int)count.Value];
        for (int i = 0; i < arguments.Length; i++)
        {
            var register = new BeamOperand(BeamOperandParameters.X, i);
            if (!values.TryGetValue(register, out int value) || value < 0 && body[-value].Operands[1] != register)
            {
                return null;
            }

            arguments[i] = value;
            if (value >= 0)
            {
                lastUse[value] = operations.Count;
            }
        }

        // Each source is read before the constructor writes its result.
        // Retire last uses at that point, then choose the lowest free X.
        var plan = CreateLayoutProbe();
        using var buffer = plan.instructions;
        plan.EmitClosureAllocation(words, (int)live.Value, functions);
        var registers = Enumerable.Range(0, (int)live.Value).ToList();
        var occupied = registers.Where(input => lastUse[input] >= 0).ToHashSet();
        for (int index = 0; index < operations.Count; index++)
        {
            var (op, inputs) = operations[index];
            if (lastUse[registers.Count] < 0)
            {
                return null;
            }

            foreach (int input in inputs)
            {
                if (lastUse[input] == index)
                {
                    occupied.Remove(registers[input]);
                }
            }

            int x = 0;
            while (occupied.Contains(x))
            {
                x++;
            }

            if (x >= FirstReservedXRegister)
            {
                return null;
            }

            occupied.Add(x);
            registers.Add(x);
            if (op.Definition.Opcode == MakeFun)
            {
                plan.Op(MakeFun, BeamWire.UnsignedTag, (int)op.Operands[0].Value);
                plan.Operand(XRegisterTag, x);
                buffer.WriteByte(ExtendedListOperand);
                plan.Operand(BeamWire.UnsignedTag, inputs.Length);
                foreach (int input in inputs)
                {
                    plan.Operand(XRegisterTag, registers[input]);
                }
            }
            else
            {
                plan.Op(PutList, XRegisterTag, registers[inputs[0]]);
                if (inputs.Length == 1)
                {
                    plan.Operand(AtomTag, NilAtomIndex);
                }
                else
                {
                    plan.Operand(XRegisterTag, registers[inputs[1]]);
                }

                plan.Operand(XRegisterTag, x);
            }
        }

        var moves = new List<(int Destination, int Source)>();
        for (int i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] >= 0 && registers[arguments[i]] != i)
            {
                moves.Add((i, registers[arguments[i]]));
            }
        }

        plan.EmitArgumentMoves(moves, []);
        for (int i = arguments.Length - 1; i >= 0; i--)
        {
            if (arguments[i] < 0)
            {
                int move = -arguments[i];
                buffer.Write(code.Span[body[move].Offset..body[move + 1].Offset]);
            }
        }

        buffer.Write(code.Span[body[lines].Offset..body[cursor].Offset]);
        bool local = body[cursor].Definition.Opcode == TailLocalCallWithFrame;
        plan.Op(local ? TailLocalCall : TailExternalCall, BeamWire.UnsignedTag, arguments.Length);
        plan.Operand(local ? LabelTag : BeamWire.UnsignedTag, (int)target.Value);
        highestOpcode = Math.Max(highestOpcode, plan.highestOpcode);
        end = cursor;

        return buffer.ToArray();
    }

    private bool AllowsUnframedTerminalClosureCall(int import)
    {
        return !atoms.TryGetValue("erlang", out int erlang)
            || !(IsTrap(AutoImportNames.Link, 1) || IsTrap(AutoImportNames.Unlink, 1) || IsTrap("!", 2)
                || IsTrap(AutoImportNames.MonitorNode, 2) || IsTrap(AutoImportNames.GroupLeader, 2)
                || IsTrap(AutoImportNames.Exit, 2));

        bool IsTrap(string function, int arity) => atoms.TryGetValue(function, out int functionAtom)
            && imports.TryGetValue((erlang, functionAtom, arity), out int target) && target == import;
    }
}
