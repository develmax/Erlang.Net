using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ForwardGcBifCallArguments(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || !code.Span.Contains(GcBifOne) && !code.Span.Contains(GcBifTwo) && !code.Span.Contains(GcBifThree)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        int start = -1;
        bool? unprotected = null;
        for (int index = 0; index + 2 < body.Count; index++)
        {
            BeamInstruction instruction = body[index];
            if (instruction.Definition.Opcode == FunctionInfo)
            {
                start = index + 1;
                unprotected = null;
            }

            if (start >= 0 && index + 3 < body.Count
                && instruction.Definition.Opcode is GcBifOne or GcBifTwo or GcBifThree
                && instruction.Operands[0].Value.IsZero
                && instruction.Operands[^1] is { Kind: BeamOperandParameters.X, TypeIndex: null } produced
                && produced.Value > 0 && (unprotected ??= HasUnprotectedCallKillSchedule(body, start)))
            {
                // An empty frame consumes no X operands. A unary call sees
                // only X0, so the old temporary can die before allocation.
                if (body[index + 1] is { Definition.Opcode: Allocate, Operands: [{ Value.IsZero: true }, var live] }
                    && produced.Value < live.Value
                    && body[index + 2] is { Definition.Opcode: Move, Operands: [var read, var result] }
                    && read == produced && IsBareX0(result)
                    && body[index + 3] is { Definition.Opcode: LocalCall or ExternalCall, Operands: [{ Value.IsOne: true }, _] })
                {
                    int write = body[index + 1].Offset - CompactRegisterCountWidth((int)produced.Value);
                    output.Write(code.Span[copied..write]);
                    WriteRegister(output, result);
                    output.WriteByte(Allocate);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 0);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
                    copied = body[index + 3].Offset;
                    index += 2;
                    continue;
                }

                // is_list/1 admits improper lists as well. Keep the failure
                // operand on length/1 even though the list type is known.
                if (index > start && instruction.Definition.Opcode == GcBifOne
                    && instruction.Operands is [_, _, var operation, var list, _] && IsBareX0(list)
                    && body[index - 1] is { Definition.Opcode: IsList, Operands: [_, var checkedList] }
                    && checkedList == list && IsMove(body[index + 1], produced, list)
                    && body[index + 2].Definition.Opcode == Return
                    && atoms.TryGetValue(ErlangModuleNames.Module, out int erlang)
                    && atoms.TryGetValue(AutoImportNames.Length, out int length)
                    && imports.TryGetValue((erlang, length, 1), out int import)
                    && operation.Value == (emittedImports?[import] ?? import))
                {
                    int input = body[index + 1].Offset - CompactRegisterCountWidth((int)produced.Value)
                        - CompactRegisterCountWidth((int)list.Value);
                    output.Write(code.Span[copied..input]);
                    output.WriteByte(ExtendedTypedRegisterOperand);
                    WriteRegister(output, list);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, GetOperandTypeIndex((ProperListTypeBits, null, null, null)));
                    WriteRegister(output, list);
                    copied = body[index + 2].Offset;
                    index++;
                    continue;
                }
            }

            if (start < 0 || instruction.Definition.Opcode is not (GcBifOne or GcBifTwo or GcBifThree)
                || instruction.Operands[0] is not { Kind: BeamOperandParameters.Failure, Value.IsZero: true }
                || instruction.Operands[^1] is not { Kind: BeamOperandParameters.X, TypeIndex: null } temporary
                || body[index + 1] is not
                {
                    Definition.Opcode: Move,
                    Operands: [var copiedValue, { Kind: BeamOperandParameters.X, TypeIndex: null } destination]
                } || copiedValue != temporary || destination == temporary
                || !(unprotected ??= HasUnprotectedCallKillSchedule(body, start))
                || !ReachesGcBifCallArgument(
                    body,
                    index + 2,
                    temporary,
                    destination
                ))
            {
                continue;
            }

            // The collecting instruction observes the same incoming X/Y roots.
            // Its result overwrites only the old copy's destination.
            int target = body[index + 1].Offset - CompactRegisterCountWidth((int)temporary.Value);
            output.Write(code.Span[copied..target]);
            WriteRegister(output, destination);
            copied = body[index + 2].Offset;
            index++;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static bool ReachesGcBifCallArgument(
        IReadOnlyList<BeamInstruction> body,
        int start,
        BeamOperand temporary,
        BeamOperand destination
    )
    {
        bool overwritten = false;
        for (int index = start; index < body.Count; index++)
        {
            BeamInstruction instruction = body[index];
            if (instruction.Definition.Opcode is Line or InitYRegisters)
            {
                continue;
            }

            if (ReadFixedOutgoingCallArity(instruction) is { } arity)
            {
                return destination.Value < arity && (overwritten || temporary.Value >= arity);
            }

            if (instruction is not { Definition.Opcode: Move, Operands: [var source, var target] }
                || SameProjectionRegister(source, destination) || SameProjectionRegister(target, destination)
                || !overwritten && SameProjectionRegister(source, temporary))
            {
                return false;
            }

            overwritten |= SameProjectionRegister(target, temporary);
        }

        return false;
    }
}
