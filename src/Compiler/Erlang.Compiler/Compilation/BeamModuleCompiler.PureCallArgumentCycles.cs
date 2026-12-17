using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? FoldPureCallArgumentCycles(ReadOnlyMemory<byte> code, int labelCount) =>
        !ModuleOptimizationDisabled && (code.Span.Contains(Move) || code.Span.Contains(BifZero))
            && DecodeLateAtomicProjectionSlots(code, labelCount) is { } decoded
            ? RewritePureCallArgumentCycles(code, decoded.Body)
            : null;

    private static byte[]? RewritePureCallArgumentCycles(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body
    )
    {
        using var output = new MemoryStream();
        BeamProjectionFlow? flow = null;
        int copied = 0;
        for (int index = 0; index < body.Count; index++)
        {
            int call = ReadPrependedBifRotation(body, index);
            if (call >= 0)
            {
                output.Write(code.Span[copied..body[index].Offset]);
                for (int register = (int)body[index].Operands[1].Value; register > 0; register--)
                {
                    output.WriteByte(Move);
                    BeamCompactWriter.Write(output, XRegisterTag, register - 1);
                    BeamCompactWriter.Write(output, XRegisterTag, register);
                }

                output.WriteByte(BifZero);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, body[index].Operands[0].Value);
                BeamCompactWriter.Write(output, XRegisterTag, 0);
                index = call - 1;
                copied = body[call].Offset;
            }
            else if (ReadProjectedTailArgumentCycle(body, index, ref flow) is { } projected)
            {
                output.Write(code.Span[copied..body[index].Offset]);
                WriteProjection(index + 1, projected.FieldRegister);
                WriteProjection(index + 2, projected.Carrier);
                if (projected.RetainInitialProjection)
                {
                    output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
                }

                WriteCallArgumentCycle(output, projected.Registers);
                index = projected.End - 1;
                copied = body[projected.End].Offset;
            }
            else if (ReadTupleArgumentCycle(body, index, ref flow) is { } fields)
            {
                output.Write(code.Span[copied..body[index].Offset]);
                WriteProjection(fields.First, fields.Next, fields.Tuple);
                WriteProjection(fields.Second, fields.Last, fields.Tuple);
                if (fields.Registers.Count > 0)
                {
                    WriteCallArgumentCycle(output, fields.Registers);
                }

                index = fields.End - 1;
                copied = body[fields.End].Offset;
            }
            else if (ReadPureCallArgumentCycle(body, index) is { } plan)
            {
                output.Write(code.Span[copied..body[index].Offset]);
                WriteCallArgumentCycle(output, plan.Registers);
                index = plan.End - 1;
                copied = body[plan.End].Offset;
            }
            else if ((ReadConstructedTailRestores(body, index) ?? ReadInterruptedExchangeLoads(body, index)) is { } restores)
            {
                output.Write(code.Span[copied..body[index].Offset]);
                foreach (int restore in restores.Order)
                {
                    output.Write(code.Span[body[restore].Offset..body[restore + 1].Offset]);
                }

                index = restores.End - 1;
                copied = body[restores.End].Offset;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void WriteProjection(int index, BeamOperand destination, BeamOperand? source = null)
        {
            IReadOnlyList<BeamOperand> operands = body[index].Operands;
            output.WriteByte(GetTupleElement);
            WriteRegister(output, source ?? operands[0]);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, operands[1].Value);
            WriteRegister(output, destination);
        }
    }

    // beam_block runs swap_opt before sort_moves. A saved result can split
    // an exchange, leaving independent restores in front of the store.
    private static (int End, int[] Order)? ReadInterruptedExchangeLoads(IReadOnlyList<BeamInstruction> body, int start)
    {
        if (start + 3 >= body.Count || body[start] is not
            {
                Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.Y, TypeIndex: null } saved,
                { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: false } temporary]
            }
            || body[start + 1] is not { Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.Y }, _] })
        {
            return null;
        }

        int end = start + 1;
        var destinations = new HashSet<int> { (int)temporary.Value };
        while (end < body.Count && body[end] is
            {
                Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.Y, TypeIndex: null },
                { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: false } destination]
            })
        {
            if (!destinations.Add((int)destination.Value))
            {
                return null;
            }

            end++;
        }

        if (end <= start + 1 || end >= body.Count || body[end] is not
            { Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: true } result, var slot] }
            || slot != saved || FindSwapClosingMove(
                body,
                end + 1,
                temporary,
                result
            ) < 0)
        {
            return null;
        }

        int[] order = Enumerable.Range(start, end - start).ToArray();
        SortOutgoingStackLoads(body, order, preserveReceiver: false);

        return order.SequenceEqual(Enumerable.Range(start, order.Length)) ? null : (end, order);
    }

    private static (int End, int[] Order)? ReadConstructedTailRestores(IReadOnlyList<BeamInstruction> body, int start)
    {
        if (start == 0 || body[start - 1] is not
            { Definition.Opcode: PutTuple, Operands: [{ Kind: BeamOperandParameters.X } tuple, ..] }
            || body[start].Definition.Opcode != Move)
        {
            return null;
        }

        var restores = new Dictionary<int, int>();
        int end = start;
        while (end < body.Count && body[end] is
            {
                Definition.Opcode: Move,
                Operands:
                [{ Kind: BeamOperandParameters.Y, TypeIndex: null }, { Kind: BeamOperandParameters.X, TypeIndex: null } to]
            })
        {
            if (to.Value == tuple.Value || !restores.TryAdd((int)to.Value, end))
            {
                return null;
            }

            end++;
        }

        int call = end;
        while (call < body.Count && body[call].Definition.Opcode == Line)
        {
            call++;
        }

        if (restores.Count < 2 || call == body.Count
            || body[call].Definition.Opcode is not (TailLocalCallWithFrame or TailExternalCallWithFrame)
            || restores.Keys.Max() >= body[call].Operands[0].Value)
        {
            return null;
        }

        // The constructor supplies one argument. Schedule the independent
        // copies for the rest, then apply beam_block:sort_moves_1. The last
        // move to X0 stays adjacent to the call for the loader.
        int[] present = restores.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray();
        int[] ordered = IndependentCallMoveOrder(present.Length).Select(index => present[index]).ToArray();
        SortOutgoingStackLoads(body, ordered, preserveReceiver: restores.ContainsKey(0));

        return ordered.Where((index, offset) => index != start + offset).Any() ? (end, ordered) : null;
    }

    private static int ReadPrependedBifRotation(IReadOnlyList<BeamInstruction> body, int start)
    {
        // A no-argument BIF does not read X. Verify the complete
        // permutation before assigning its result straight to X0.
        if (body[start] is not
            {
                Definition.Opcode: BifZero,
                Operands: [_, { Kind: BeamOperandParameters.X, TypeIndex: null } result]
            } || result.Value < 2 || result.Value >= FirstReservedXRegister)
        {
            return -1;
        }

        int arity = (int)result.Value + 1;
        int end = start + arity;
        if (end >= body.Count || body[end].Definition.Opcode is not (TailLocalCall or TailExternalCall)
            || body[end].Operands[0].Value != arity)
        {
            return -1;
        }

        var values = Enumerable.Range(0, arity).ToArray();
        for (int index = start + 1; index < end; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Swap,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } left,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } right]
                } || left.Value >= arity || right.Value >= arity)
            {
                return -1;
            }

            int x = (int)left.Value;
            int y = (int)right.Value;
            (values[x], values[y]) = (values[y], values[x]);
        }

        return values[0] == arity - 1 && Enumerable.Range(1, arity - 1).All(x => values[x] == x - 1) ? end : -1;
    }

    private static void WriteCallArgumentCycle(Stream output, List<int> registers)
    {
        int first = registers.IndexOf(registers.Min());
        // beam_ssa_codegen walks the cycle from its lowest destination.
        for (int position = 1; position + 1 < registers.Count; position++)
        {
            WriteSwap(registers[(first + position + 1) % registers.Count],
                registers[(first + position) % registers.Count]);
        }

        WriteSwap(registers[first], registers[(first + registers.Count - 1) % registers.Count]);

        void WriteSwap(int source, int destination)
        {
            output.WriteByte(Swap);
            BeamCompactWriter.Write(output, XRegisterTag, source);
            BeamCompactWriter.Write(output, XRegisterTag, destination);
        }
    }

    private static (int End, List<int> Registers, BeamOperand Carrier, BeamOperand FieldRegister, bool RetainInitialProjection)?
        ReadProjectedTailArgumentCycle(IReadOnlyList<BeamInstruction> body, int start, ref BeamProjectionFlow? flow)
    {
        if (start + 4 >= body.Count
            || body[start + 1] is not
            {
                Definition.Opcode: GetTupleElement,
                Operands:
                [
                { Kind: BeamOperandParameters.X, TypeIndex: null } tuple,
                { Kind: BeamOperandParameters.Unsigned } first,
                { Kind: BeamOperandParameters.X, TypeIndex: null } initialDestination
                ]
            }
            || body[start + 2] is not
            {
                Definition.Opcode: GetTupleElement,
                Operands:
                [
                    var source,
                { Kind: BeamOperandParameters.Unsigned } second,
                { Kind: BeamOperandParameters.X, TypeIndex: null } output
                ]
            }
            || source != tuple || first == second || tuple == output || initialDestination == output
            || body[start + 3] is not
            {
                Definition.Opcode: Move,
                Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } temporary, var restored]
            }
            || restored != tuple)
        {
            return null;
        }

        int after = start + 4;
        int call = after;
        while (call < body.Count && body[call].Definition.Opcode == Line)
        {
            call++;
        }

        if (call == body.Count || body[call].Definition.Opcode is not
            (TailLocalCall or TailExternalCall or TailLocalCallWithFrame or TailExternalCallWithFrame))
        {
            return null;
        }

        var arity = body[call].Operands[0].Value;
        if (temporary.Value < arity
            || tuple.Value >= arity || output.Value >= arity
            || !(flow ??= new BeamProjectionFlow(body)).HasCheckedTupleField(start, tuple, first)
            || !flow.HasCheckedTupleField(start, tuple, second))
        {
            return null;
        }

        int carrier = (int)tuple.Value;
        int result = (int)output.Value;
        if (body[start] is { Definition.Opcode: Move, Operands: [var saved, var backup] }
            && saved == initialDestination && backup == temporary && saved != tuple && saved.Value < arity)
        {
            return (after, [carrier, (int)saved.Value, result], tuple, output, false);
        }

        // A displaced argument can remain in its original register.
        // Project into its backup and consume the tuple on the final
        // read, then rotate the three outgoing values simultaneously.
        if (initialDestination == temporary && body[start] is
            {
                Definition.Opcode: Move,
                Operands: [var displaced, { Kind: BeamOperandParameters.X, TypeIndex: null } target]
            } && displaced == output && target != tuple && target != output && target.Value < arity)
        {
            return (after, [carrier, (int)target.Value, result], tuple, target, false);
        }

        if (initialDestination == temporary && body[start] is
            {
                Definition.Opcode: GetTupleElement,
                Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } parent, var field, var destination]
            }
            && parent == destination && parent != tuple && parent != output && parent.Value < arity
            && HasLocalTupleCheck(
                body,
                start,
                parent,
                field
            ))
        {
            return (after, [carrier, result], tuple, output, true);
        }

        return null;
    }

    // reserve_xregs prefers the outgoing registers. While the tuple is
    // still live the first field must use the next free X register. The
    // second field can reuse the tuple unless it too is an argument.
    private static (int First, int Second, int End, BeamOperand Tuple, BeamOperand Next, BeamOperand Last, List<int> Registers)?
        ReadTupleArgumentCycle(IReadOnlyList<BeamInstruction> body, int start, ref BeamProjectionFlow? flow)
    {
        bool retained = body[start].Definition.Opcode == Move;
        int first = retained ? start + 1 : start;
        if (first + 2 >= body.Count
            || body[first] is not
            {
                Definition.Opcode: GetTupleElement,
                Operands: [var input, var left, var a]
            }
            || body[first + 1] is not
            {
                Definition.Opcode: GetTupleElement,
                Operands: [var source, var right, var b]
            }
            || source != input || left == right || input == a || a == b
            || !IsX(input) || !IsX(a) || !IsX(b))
        {
            return null;
        }

        int end = first + 2;
        BeamOperand tuple = input;
        BeamOperand next = b;
        BeamOperand last = tuple;
        BeamOperand scratch = a;
        // ssa_opt_get_tuple_element sorts consecutive reads of the same
        // tuple before register allocation. An early destructive read of
        // the low field can therefore induce an outgoing exchange.
        bool reversed = b == input;
        bool displaced = false;
        bool forward = false;
        bool direct = false;
        bool retainedAfterReads = false;
        if (reversed && retained)
        {
            // The move protects an argument from the first projection.
            // Keep it in place while the tuple is live. Its backup is the
            // first free X register and the last read consumes the tuple.
            if (body[start].Operands is not [var original, var backup] || original != a
                || !IsX(backup) || backup.Value != a.Value + 1 || input.Value >= a.Value
                || left.Value >= right.Value)
            {
                return null;
            }

            displaced = true;
            next = backup;
            if (body[end] is { Definition.Opcode: Swap, Operands: [var x, var y] }
                && (x == tuple && y == a || y == tuple && x == a))
            {
                forward = true;
                end++;
            }
        }
        else if (reversed && left.Value < right.Value && end + 1 < body.Count
            && body[end] is { Definition.Opcode: Move, Operands: [var result, var destination] }
            && result == a && IsX(destination) && destination != tuple && destination != a
            && body[end + 1] is { Definition.Opcode: Move, Operands: [var repeated, var replaced] }
            && replaced == a && IsX(repeated) && repeated != a && repeated != destination && repeated != tuple)
        {
            // The first field is forwarded once and its register is then
            // overwritten. Prefer the final destination from the outset.
            direct = true;
            next = destination;
            end += 2;
        }
        else if (!reversed && !retained && end + 1 < body.Count
            && body[end] is { Definition.Opcode: Move, Operands: [var keptSource, var retainedTuple] }
            && keptSource == tuple && IsX(retainedTuple) && retainedTuple.Value == b.Value + 1
            && b.Value == tuple.Value + 1 && a.Value > retainedTuple.Value && left.Value < right.Value
            && body[end + 1] is { Definition.Opcode: Move, Operands: [var field, var targetRegister] }
            && field == a && targetRegister == tuple)
        {
            // Both fields and the original tuple are live at the call.
            retainedAfterReads = true;
            last = retainedTuple;
            end += 2;
        }
        else if (reversed)
        {
            if (left.Value <= right.Value)
            {
                return null;
            }

            next = a;
        }
        else if (retained)
        {
            if (body[start].Operands is not [var original, var saved] || saved != input || original != a
                || input.Value != b.Value + 1)
            {
                return null;
            }

            tuple = original;
            last = input;
        }
        else
        {
            if (body[end] is not { Definition.Opcode: Move, Operands: [var projected, var target] }
                || projected != a || target != tuple)
            {
                return null;
            }

            end++;
            if (end < body.Count && body[end] is { Definition.Opcode: Move, Operands: [var from, var to] }
                && from == b && to == a)
            {
                scratch = b;
                next = a;
                end++;
            }
        }

        int call = end;
        while (call < body.Count && body[call].Definition.Opcode == Line)
        {
            call++;
        }

        if (call >= body.Count || body[call].Definition.Opcode is not
            (LocalCall or ExternalCall or TailLocalCall or TailExternalCall or TailLocalCallWithFrame or TailExternalCallWithFrame))
        {
            return null;
        }

        var arity = body[call].Operands[0].Value;
        // All untouched X arguments are still live at the call. This
        // includes any registers between the carrier and the second field.
        if (tuple.Value >= arity || next.Value >= arity
            || (retained && !displaced ? last.Value >= arity || next.Value != tuple.Value + 1
                : !reversed && (scratch.Value < arity || next.Value < tuple.Value)))
        {
            return null;
        }

        int checkedAt = start;
        while (checkedAt > 0 && body[checkedAt - 1] is
            {
                Definition.Opcode: Move,
                Operands: [{ Kind: BeamOperandParameters.X }, { Kind: BeamOperandParameters.Y }]
            })
        {
            checkedAt--;
        }

        // Allocation preserves precisely the live X prefix. Y saves do
        // not modify it and no labels or other instructions may intervene.
        if (checkedAt > 0 && body[checkedAt - 1] is { Definition.Opcode: Allocate, Operands: [_, var live] }
            && tuple.Value < live.Value)
        {
            checkedAt--;
        }

        if (!(flow ??= new BeamProjectionFlow(body)).HasCheckedTupleField(checkedAt, tuple, left)
            || !flow.HasCheckedTupleField(checkedAt, tuple, right))
        {
            return null;
        }

        if (direct)
        {
            return a.Value < arity ? (first, first + 1, end - 1, tuple, next, tuple, []) : null;
        }

        if (retainedAfterReads && last.Value >= arity)
        {
            return null;
        }

        if (displaced)
        {
            // Compose the final argument permutation before breaking cycles.
            List<int> moves = forward
                ? [(int)tuple.Value, (int)next.Value, (int)a.Value]
                : [(int)a.Value, (int)next.Value];

            return (first, first + 1, end, tuple, next, tuple, moves);
        }

        List<int> cycle = [(int)tuple.Value, (int)next.Value];
        if (retained || retainedAfterReads)
        {
            cycle.Add((int)last.Value);
        }

        return reversed
            ? (first + 1, first, end, tuple, next, last, cycle)
            : (first, first + 1, end, tuple, next, last, cycle);

        static bool IsX(BeamOperand operand) => operand is { Kind: BeamOperandParameters.X, TypeIndex: null };
    }

    private static (int End, List<int> Registers)? ReadPureCallArgumentCycle(
        IReadOnlyList<BeamInstruction> body,
        int start
    )
    {
        if (body[start] is not
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.X, TypeIndex: null } source,
                { Kind: BeamOperandParameters.X, TypeIndex: null } scratch]
            } || source == scratch || source.Value >= FirstReservedXRegister)
        {
            return null;
        }

        int destination = (int)source.Value;
        var registers = new List<int> { destination };
        for (int index = start + 1; index < body.Count; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } input,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } output]
                } || output.Value != destination)
            {
                return null;
            }

            if (input == scratch)
            {
                int afterMoves = index + 1;
                int call = afterMoves;
                while (call < body.Count && body[call].Definition.Opcode == Line)
                {
                    call++;
                }

                // A direct call uses only its declared X prefix and leaves the scratch dead.
                if (registers.Count > 1 && call < body.Count && body[call].Definition.Opcode
                    is LocalCall or ExternalCall or TailLocalCall or TailExternalCall
                        or TailLocalCallWithFrame or TailExternalCallWithFrame)
                {
                    var arity = body[call].Operands[0].Value;
                    if (scratch.Value >= arity && registers.All(register => register < arity))
                    {
                        return (afterMoves, registers);
                    }
                }

                return null;
            }

            if (input.Value >= FirstReservedXRegister || registers.Contains((int)input.Value))
            {
                return null;
            }

            destination = (int)input.Value;
            registers.Add(destination);
        }

        return null;
    }
}
