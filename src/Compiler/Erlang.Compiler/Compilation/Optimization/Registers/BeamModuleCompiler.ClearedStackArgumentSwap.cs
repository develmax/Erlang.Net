using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static bool IsBinaryCallAfterLines(IReadOnlyList<BeamInstruction> body, int index)
    {
        while (index < body.Count && body[index].Definition.Opcode == Line)
        {
            index++;
        }

        return index < body.Count && body[index].Definition.Opcode is (LocalCall or ExternalCall or TailLocalCall or TailExternalCall)
            && body[index].Operands[0].Value == 2;
    }

    private static bool TryReuseConsInput(
        IReadOnlyList<BeamInstruction> body,
        int first,
        out BeamOperand head,
        out BeamOperand result
    )
    {
        head = result = null!;
        if (first + 3 >= body.Count || body[first] is not
            {
                Definition.Opcode: Move, Operands: [var input, { Kind: BeamOperandParameters.X, TypeIndex: null } saved]
            } || !IsBareX0(input) || saved == input
            || body[first + 1] is not
            {
                Definition.Opcode: PutList, Operands: [
                { Kind: BeamOperandParameters.X, TypeIndex: null } item, { Kind: BeamOperandParameters.Nil }, var cell]
            }
            || cell != input || item == input || item == saved
            || body[first + 2] is not { Definition.Opcode: PutList, Operands: [var use, var tail, var pair] }
            || use != saved || tail != input || pair != input)
        {
            return false;
        }

        // The first cons may overwrite its head only if neither that
        // register nor the saved temporary is needed by any outer cons.
        int index = first + 3;
        while (index < body.Count && body[index] is
            { Definition.Opcode: PutList, Operands: [var value, var rest, var destination] })
        {
            if (rest != input || destination != input || SameProjectionRegister(value, item) || SameProjectionRegister(value, saved))
            {
                return false;
            }

            index++;
        }

        head = item;
        result = input;

        return index < body.Count && body[index].Definition.Opcode == Return;
    }

    private byte[]? SwapClearedStackCallArguments(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(Move)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int first = 0; first + 3 < body.Count; first++)
        {
            // A stack save remains live after the call. Keep that write,
            // but use the incoming X register to close the copy cycle.
            if (body[first] is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } source,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } savedInput]
                }
                && body[first + 1] is { Definition.Opcode: Move, Operands: [var other, var replaced] }
                && source == replaced && IsBareX0(other) && source.Value.IsOne
                && IsMove(body[first + 2], savedInput, other)
                && IsBinaryCallAfterLines(body, first + 3))
            {
                output.Write(code.Span[copied..body[first + 1].Offset]);
                output.WriteByte(Swap);
                WriteRegister(output, other);
                WriteRegister(output, source);
                copied = body[first + 3].Offset;
                first += 2;
                continue;
            }

            if (TryReuseConsInput(
                body,
                first,
                out var headRegister,
                out var resultRegister
            ))
            {
                output.Write(code.Span[copied..body[first].Offset]);
                output.WriteByte(PutList);
                WriteRegister(output, headRegister);
                BeamCompactWriter.Write(output, AtomTag, 0);
                WriteRegister(output, headRegister);
                output.WriteByte(PutList);
                WriteRegister(output, resultRegister);
                WriteRegister(output, headRegister);
                WriteRegister(output, resultRegister);
                copied = body[first + 3].Offset;
                first += 2;
                continue;
            }

            if (first + 6 >= body.Count || body[first] is not
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } left,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } temporary]
                }
                || body[first + 1] is not
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } right, var destination]
                } || destination != left || left.Value >= right.Value
                || body[first + 2] is not
                {
                    Definition.Opcode: Move, Operands: [var saved, var outgoing]
                } || saved != temporary || outgoing != right)
            {
                continue;
            }

            int clear = first + 3;
            var constants = new SortedDictionary<int, int>();
            while (body[clear] is
                {
                    Definition.Opcode: Move,
                    Operands: [var literal, { Kind: BeamOperandParameters.X, TypeIndex: null } target]
                } && IsNonRegisterValue(literal) && target != left && target != right
                && constants.TryAdd((int)target.Value, clear))
            {
                clear++;
            }

            if (constants.Count == 0 || body[clear].Definition.Opcode != InitYRegisters
                || !body[clear].Operands.Contains(temporary))
            {
                continue;
            }

            int call = clear + 1;
            while (body[call].Definition.Opcode == Line)
            {
                call++;
            }

            if (body[call] is not
                { Definition.Opcode: LocalCall or ExternalCall, Operands: [var arity, _] }
                || right.Value >= arity.Value || constants.Keys.Last() >= arity.Value
                || !HasUnprotectedCheckedFailureRegion(body, first, call))
            {
                continue;
            }

            // A plain literal move does not collect or observe the scratch.
            // The existing clear still initializes its slot for the call.
            output.Write(code.Span[copied..body[first].Offset]);
            foreach (int constant in constants.Values.Reverse())
            {
                output.Write(code.Span[body[constant].Offset..body[constant + 1].Offset]);
            }

            output.WriteByte(Swap);
            WriteRegister(output, left);
            WriteRegister(output, right);
            copied = body[clear].Offset;
            first = call;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }
}
