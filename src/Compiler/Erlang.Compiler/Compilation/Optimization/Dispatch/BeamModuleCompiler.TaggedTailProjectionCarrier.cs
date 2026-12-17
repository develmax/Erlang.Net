using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ReuseTaggedTailProjectionCarrier(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(IsTaggedTuple) && !code.Span.Contains(SelectValue)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        var result = new BeamOperand(BeamOperandParameters.X, 0);
        var temporary = new BeamOperand(BeamOperandParameters.X, 1);
        var edits = new List<CodeEdit>();
        for (int start = 1; start + 4 < body.Count; start++)
        {
            bool selected = start >= 4 && body[start].Definition.Opcode == Label
                && body[start - 1].Definition.Opcode == SelectValue
                && IsProjectedTagSelection(body, start - 3, start - 1)
                && body[start - 1].Operands.Skip(4).Where((_, i) => i % 2 == 0)
                    .Any(label => label.Value == body[start].Operands[0].Value)
                && body[start - 3] is { Definition.Opcode: TestArity, Operands: [_, var tested, _] }
                && tested == result;
            if (!selected && (body[start - 1].Definition.Opcode is not (LocalCall or ExternalCall)
                || body[start] is not
                {
                    Definition.Opcode: IsTaggedTuple,
                    Operands: [{ Kind: BeamOperandParameters.Label, Value.Sign: > 0 }, var carrier, _, _]
                } || carrier != result))
            {
                continue;
            }

            var width = selected ? body[start - 3].Operands[2] : body[start].Operands[2];
            if (body[start + 1] is not
                {
                    Definition.Opcode: TestHeap,
                    Operands: [{ Kind: BeamOperandParameters.Unsigned, Value.Sign: > 0 }, { Value.IsOne: true }]
                }
                || body[start + 2] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var source, { Value.Sign: > 0 } field, var projected]
                }
                || source != result || projected != temporary || field.Value >= width.Value
                || !IsTupleConstruction(body[start + 3], temporary))
            {
                continue;
            }

            int terminal = start + 4;
            while (terminal < body.Count && IsTupleConstruction(body[terminal], result))
            {
                terminal++;
            }

            // An outer argument can consume X0 and overwrite X1 in
            // the same instruction. Do not reuse X0 if the outer tuple
            // still reads X1, or if the carrier is a separate operand.
            int arity = 1;
            if (selected && terminal + 1 < body.Count && body[terminal] is
                {
                    Definition.Opcode: PutTuple, Operands: [var outgoing, _, ..]
                } outer && outgoing == temporary && outer.Operands.Skip(2).Contains(result)
                && !outer.Operands.Skip(2).Any(value => SameProjectionRegister(value, temporary))
                && body[terminal + 1] is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.Y }, var first]
                } && first == result)
            {
                arity = 2;
                terminal += 2;
            }

            if (terminal < body.Count && body[terminal].Definition.Opcode == Line)
            {
                terminal++;
            }

            if (terminal >= body.Count || body[terminal] is not
                {
                    Definition.Opcode: TailLocalCallWithFrame or TailExternalCallWithFrame,
                    Operands: [var arguments, _, _]
                } || arguments.Value != arity)
            {
                continue;
            }

            // The tuple lives through the check and the GC root boundary.
            // On success its final read can use the result register because
            // the old projection register is dead before the tail transfer.
            int offset = body[start + 2].Offset + 1;
            var projection = new BeamCursor(code[offset..body[start + 3].Offset]);
            _ = BeamCompactReader.Read(projection);
            _ = BeamCompactReader.Read(projection);
            ReplaceTemporary(projection, offset);

            offset = body[start + 3].Offset + 1;
            var tuple = new BeamCursor(code[offset..body[start + 4].Offset]);
            _ = BeamCompactReader.Read(tuple);
            _ = tuple.ReadByte();
            _ = BeamCompactReader.Read(tuple);
            foreach (var operand in body[start + 3].Operands.Skip(2))
            {
                if (operand == temporary)
                {
                    ReplaceTemporary(tuple, offset);
                    break;
                }

                _ = BeamCompactReader.Read(tuple);
            }
        }

        return ApplyDuplicatedFrameReadEdits(code, edits);

        bool IsTupleConstruction(BeamInstruction instruction, BeamOperand value)
        {
            return instruction is { Definition.Opcode: PutTuple, Operands: [var destination, _, ..] }
                && destination == result && instruction.Operands.Skip(2).Count(operand => operand == value) == 1
                && instruction.Operands.Skip(2).All(operand => operand == value || operand.TypeIndex is null
                    && operand.Kind is (BeamOperandParameters.Atom or BeamOperandParameters.Integer or BeamOperandParameters.Nil));
        }

        void ReplaceTemporary(BeamCursor cursor, int offset)
        {
            int from = offset + cursor.Position;
            _ = BeamCompactReader.Read(cursor);
            edits.Add(new CodeEdit(
                from,
                offset + cursor.Position,
                XRegisterTag,
                0
            ));
        }
    }
}
