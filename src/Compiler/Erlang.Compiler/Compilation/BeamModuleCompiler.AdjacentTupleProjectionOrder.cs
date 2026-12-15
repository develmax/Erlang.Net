using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static bool CanInterleaveEntryFields(IReadOnlyList<BeamInstruction> body, int start)
    {
        if (start < 4 || start + 5 >= body.Count || body[start].Definition.Opcode != IsTaggedTuple
            || body[start - 1].Definition.Opcode != Label
            || body[start - 2] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, var arity] })
        {
            return false;
        }

        int entry = start - 3;
        if (body[entry].Definition.Opcode == Line)
        {
            entry--;
        }

        return body[entry] is { Definition.Opcode: Label, Operands: [var rejected] }
            && body[start].Operands is [var failure, { Kind: BeamOperandParameters.X } left, _, _]
            && failure.Value == rejected.Value && left.Value < arity.Value
            && body[start + 1] is { Definition.Opcode: IsTaggedTuple, Operands: [var nextFailure, { Kind: BeamOperandParameters.X } right, _, _] }
            && nextFailure == failure && right.Value < arity.Value && left.Value < right.Value
            && body[start + 2] is { Definition.Opcode: GetTupleElement, Operands: [var first, _, { Kind: BeamOperandParameters.X } temporary] }
            && first == left && temporary.Value >= arity.Value
            && body[start + 3] is { Definition.Opcode: ExactEqualTest, Operands: [var firstFailure, var firstValue, { Kind: BeamOperandParameters.Atom }] }
            && firstFailure == failure && firstValue == temporary
            && body[start + 4] is { Definition.Opcode: GetTupleElement, Operands: [var second, _, var reused] }
            && second == right && reused == temporary
            && body[start + 5] is { Definition.Opcode: ExactEqualTest, Operands: [var secondFailure, var secondValue, { Kind: BeamOperandParameters.Atom }] }
            && secondFailure == failure && secondValue == reused;
    }

    private byte[]? OrderAdjacentTupleProjections(ReadOnlyMemory<byte> code, int labelCount)
    {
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
        for (int start = 0; start + 1 < body.Count; start++)
        {
            // A checked field used only by the call can stay in the
            // tuple until after make_fun3. A captured field cannot.
            if (SsaTypeInferenceEnabled && start >= 2 && start + 3 < body.Count
                && body[start - 2] is { Definition.Opcode: IsTaggedTuple, Operands: [_, var checkedInput, _, _] }
                && body[start - 1].Definition.Opcode == AllocateHeap
                && body[start] is { Definition.Opcode: GetTupleElement, Operands: [var input, var offset, var argument] }
                && input == checkedInput && argument is { Kind: BeamOperandParameters.X, Value.IsOne: true, TypeIndex: null }
                && body[start + 1] is { Definition.Opcode: MakeFun, Operands: [var lambda, var result, var count, ..] } closure
                && IsBareX0(result) && (input == argument || input == result && count.Value.IsZero)
                && !closure.Operands.Skip(3).Any(operand => SameProjectionRegister(operand, argument))
                && body[start + (body[start + 2].Definition.Opcode == Line ? 3 : 2)] is
                { Definition.Opcode: LocalCall or ExternalCall, Operands: [var arity, ..] } && arity.Value == 2)
            {
                output.Write(code.Span[copied..body[start].Offset]);
                if (input == argument)
                {
                    output.Write(code.Span[closure.Offset..body[start + 2].Offset]);
                    output.Write(code.Span[body[start].Offset..closure.Offset]);
                }
                else
                {
                    // X0 still holds the tuple. The fun takes X1 and the
                    // parallel argument copies form a two-register cycle.
                    output.WriteByte(MakeFun);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, lambda.Value);
                    WriteRegister(output, argument);
                    output.WriteByte(ExtendedListOperand);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 0);
                    output.WriteByte(GetTupleElement);
                    WriteRegister(output, input);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, offset.Value);
                    WriteRegister(output, input);
                    output.WriteByte(Swap);
                    WriteRegister(output, input);
                    WriteRegister(output, argument);
                    highestOpcode = Math.Max(highestOpcode, Swap);
                }

                copied = body[start + 2].Offset;
                start++;
                continue;
            }

            // Match each argument column through its literal field
            // before testing the next tuple. Both failures must reach
            // func_info with all original argument registers intact.
            if (SsaTypeInferenceEnabled && CanInterleaveEntryFields(body, start))
            {
                output.Write(code.Span[copied..body[start + 1].Offset]);
                output.Write(code.Span[body[start + 2].Offset..body[start + 4].Offset]);
                output.Write(code.Span[body[start + 1].Offset..body[start + 2].Offset]);
                copied = body[start + 4].Offset;
                start += 5;
                continue;
            }

            if (body[start] is not { Definition.Opcode: GetTupleElement, Operands: [var source, _, _] }
                || !IsBareProjectionRegister(source))
            {
                continue;
            }

            if (SsaTypeInferenceEnabled && source is { Kind: BeamOperandParameters.X, Value.IsZero: true }
                && ReadIndependentTailFields(body, start) is { } fields)
            {
                output.Write(code.Span[copied..body[start].Offset]);
                // Sinking independent definitions to the same call inserts
                // each at the front. Keep the original inputs until read.
                for (int index = fields.Count - 1; index >= 0; index--)
                {
                    var operands = body[start + index].Operands;
                    output.WriteByte(GetTupleElement);
                    WriteRegister(output, operands[0]);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, operands[1].Value);
                    WriteRegister(output, operands[0]);
                }

                if (fields.Exchange)
                {
                    output.WriteByte(Swap);
                    WriteRegister(output, body[start].Operands[0]);
                    WriteRegister(output, body[start + 1].Operands[0]);
                    highestOpcode = Math.Max(highestOpcode, Swap);
                }

                copied = body[fields.End].Offset;
                start = fields.End - 1;
                continue;
            }

            int end = start + 1;
            bool ordered = true;
            while (end + 1 < body.Count && body[end] is
                { Definition.Opcode: GetTupleElement, Operands: [var tuple, var field, _] } && tuple == source)
            {
                ordered &= body[end - 1].Operands[1].Value < field.Value;
                end++;
            }

            if (!ordered && AreIndependentTupleProjections(
                body,
                start,
                end,
                source
            ))
            {
                output.Write(code.Span[copied..body[start].Offset]);
                foreach (int index in Enumerable.Range(start, end - start)
                    .OrderBy(index => body[index].Operands[1].Value))
                {
                    output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
                }

                copied = body[end].Offset;
            }

            start = end - 1;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static (int Count, int End, bool Exchange)? ReadIndependentTailFields(
        IReadOnlyList<BeamInstruction> body,
        int start
    )
    {
        // Each tuple must be a distinct incoming argument, and each field
        // must replace just that argument. No label or test can intervene.
        int end = start;
        while (end < body.Count && body[end] is
            {
                Definition.Opcode: GetTupleElement,
                Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } input, _, var result]
            } && input.Value == end - start && result == input)
        {
            end++;
        }

        int count = end - start;
        bool exchange = false;
        if (count == 0 && start + 3 < body.Count
            && body[start].Operands[2] is { Kind: BeamOperandParameters.X, TypeIndex: null } temporary
            && temporary.Value >= 2 && body[start + 1] is
            {
                Definition.Opcode: GetTupleElement,
                Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsOne: true } second, _, var first]
            } && first == body[start].Operands[0]
            && body[start + 2] is { Definition.Opcode: Move, Operands: [var saved, var destination] }
            && saved == temporary && destination == second)
        {
            // The temporary holds the first field until the second tuple
            // has been consumed. Only the two result registers survive.
            count = 2;
            end = start + 3;
            exchange = true;
        }

        if (count < 2 || end >= body.Count
            || body[end] is not { Definition.Opcode: TailLocalCall or TailExternalCall, Operands: [var arity, _] }
            || arity.Value != count)
        {
            return null;
        }

        return (count, end, exchange);
    }

    private static bool AreIndependentTupleProjections(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end,
        BeamOperand source
    )
    {
        // Unlike SSA variables, physical registers can alias. Keep a run
        // untouched if any projection overwrites the tuple or another result.
        var destinations = new HashSet<BeamOperand>();
        var fields = new HashSet<int>();
        for (int index = start; index < end; index++)
        {
            var field = body[index].Operands[1];
            var destination = body[index].Operands[2];
            if (!IsBareProjectionRegister(destination) || destination == source
                || !destinations.Add(destination) || !fields.Add((int)field.Value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsBareProjectionRegister(BeamOperand operand) =>
        operand is { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null };
}
