using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ForwardLiveCallResultToArgument(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled)
        {
            return null;
        }

        IReadOnlyList<BeamInstruction> body;
        try
        {
            body = BeamInstructionReader.Read(
                new BeamCodeHeader(
                    BeamWire.FormatVersion,
                    highestOpcode,
                    labelCount,
                    exports.Count + locals.Count,
                    code
                ),
                atoms.Count + 1,
                literalBytes.Count
            );
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException)
        {
            return null;
        }

        using var result = new MemoryStream();
        int copied = 0;
        for (int index = 1; index + 3 < body.Count; index++)
        {
            if (ForwardSavedArgument(index))
            {
                while (index + 1 < body.Count && body[index + 1].Offset < copied)
                {
                    index++;
                }
                continue;
            }

            if (body[index - 1].Definition.Opcode is not (LocalCall or ExternalCall)
                || body[index] is not
                {
                    Definition.Opcode: Move, Operands:
                    [
                    { Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null } resultRegister,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } saved
                    ]
                })
            {
                continue;
            }

            if (ReadRetainedX0Reload(index + 1, saved, resultRegister) is int reload)
            {
                // Preparing the other arguments leaves X0 untouched. Keep
                // the Y copy for later uses and discard only this reload.
                result.Write(code.Span[copied..body[reload].Offset]);
                copied = body[reload + 1].Offset;
                index = reload;
                continue;
            }

            if (body[index + 1] is not
                {
                    Definition.Opcode: Move, Operands:
                    [
                        var source,
                    { Kind: BeamOperandParameters.X, Value.Sign: > 0, TypeIndex: null } argument
                    ]
                } || source != saved || !IsOutgoingArgument(index + 2, argument.Value))
            {
                continue;
            }

            // The preceding call's result is still in X0. The copy to the owned frame
            // remains live, but argument setup can also use its original definition.
            result.Write(code.Span[copied..body[index + 1].Offset]);
            result.WriteByte(Move);
            WriteRegister(result, resultRegister);
            WriteRegister(result, argument);
            copied = body[index + 2].Offset;
            index++;
        }

        if (copied == 0)
        {
            return null;
        }

        result.Write(code.Span[copied..]);

        return result.ToArray();

        bool ForwardSavedArgument(int save)
        {
            if (save + 4 >= body.Count
                || body[save] is not
                {
                    Definition.Opcode: Move, Operands: [
                    { Kind: BeamOperandParameters.X, Value.Sign: > 0, TypeIndex: null } source,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } slot]
                }
                || body[save + 1] is not
                {
                    Definition.Opcode: PutList, Operands: [_, _, { Kind: BeamOperandParameters.X, Value.Sign: > 0, TypeIndex: null } list]
                }
                || list == source
                || body[save + 2] is not
                {
                    Definition.Opcode: Move, Operands: [var constant, { Kind: BeamOperandParameters.X, Value.Sign: > 0, TypeIndex: null } target]
                }
                || !(IsFrameCopyLiteral(constant) || constant.Kind == BeamOperandParameters.Nil)
                || target == list || body[save + 3] is not
                {
                    Definition.Opcode: Move, Operands: [var restored, { Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null } zero]
                })
            {
                return false;
            }

            // Resolve the simultaneous argument moves before overwriting a live X alias.
            if (restored == slot && target == source && CallArity(save + 4) > System.Numerics.BigInteger.Max(list.Value, target.Value))
            {
                result.Write(code.Span[copied..body[save + 2].Offset]);
                result.WriteByte(Move);
                WriteRegister(result, source);
                WriteRegister(result, zero);
                result.Write(code.Span[body[save + 2].Offset..body[save + 3].Offset]);
                copied = body[save + 4].Offset;

                return true;
            }

            // A cons may use its final argument register when the displaced value has a frame copy.
            // No other argument may still need the temporary or the displaced register.
            if (restored != source || target == source || !IsMove(body[save + 4], list, source))
            {
                return false;
            }

            int arity = CallArity(save + 5);
            if (arity <= source.Value || arity <= target.Value || list.Value < arity)
            {
                return false;
            }

            using var register = new MemoryStream();
            WriteRegister(register, list);
            int end = body[save + 2].Offset;
            int destination = end - (int)register.Length;
            if (destination <= body[save + 1].Offset || !code.Span[destination..end].SequenceEqual(register.ToArray()))
            {
                return false;
            }

            result.Write(code.Span[copied..destination]);
            WriteRegister(result, source);
            result.Write(code.Span[end..body[save + 3].Offset]);
            result.WriteByte(Move);
            WriteRegister(result, slot);
            WriteRegister(result, zero);
            copied = body[save + 5].Offset;

            return true;
        }

        int CallArity(int index)
        {
            while (index < body.Count && body[index].Definition.Opcode == Line)
            {
                index++;
            }

            return index < body.Count && body[index].Definition.Opcode is LocalCall or ExternalCall
                ? (int)body[index].Operands[0].Value : 0;
        }

        int? ReadRetainedX0Reload(int first, BeamOperand saved, BeamOperand resultRegister)
        {
            int highestArgument = 0;
            int position = first;
            for (; position < body.Count; position++)
            {
                if (body[position] is
                    {
                        Definition.Opcode: Move,
                        Operands: [
                        {
                            Kind: BeamOperandParameters.Atom or BeamOperandParameters.Integer
                        or BeamOperandParameters.LiteralValue or BeamOperandParameters.Nil
                        },
                        { Kind: BeamOperandParameters.X, Value.Sign: > 0, TypeIndex: null } argument]
                    })
                {
                    highestArgument = Math.Max(highestArgument, (int)argument.Value);
                }
                else if (body[position].Definition.Opcode != Line)
                {
                    break;
                }
            }

            if (highestArgument == 0 || position + 1 >= body.Count
                || !IsMove(body[position], saved, resultRegister))
            {
                return null;
            }

            int call = position + 1;
            while (call < body.Count && body[call].Definition.Opcode == Line)
            {
                call++;
            }

            return call < body.Count && body[call].Definition.Opcode is LocalCall or ExternalCall
                && body[call].Operands[0].Value > highestArgument ? position : null;
        }

        bool IsOutgoingArgument(int next, System.Numerics.BigInteger argument)
        {
            while (next < body.Count && (body[next].Definition.Opcode == Line
                || body[next] is { Definition.Opcode: Move, Operands: [_, { Kind: BeamOperandParameters.X } target] }
                    && target.Value != argument))
            {
                next++;
            }

            return next < body.Count && body[next].Definition.Opcode is LocalCall or ExternalCall
                && body[next].Operands[0].Value > argument;
        }
    }
}
