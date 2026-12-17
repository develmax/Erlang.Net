using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? OrderCheckedNestedTupleReads(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(TestArity)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        BeamOperand outer = new(BeamOperandParameters.X, 0);
        BeamOperand inner = new(BeamOperandParameters.X, 1);
        using var output = new MemoryStream(code.Length);
        int copied = 0;
        for (int start = 0; start + 10 < body.Count; start++)
        {
            if (body[start] is not { Definition.Opcode: IsTuple, Operands: [var failed, var testedOuter] }
                || testedOuter != outer
                || body[start + 1] is not { Definition.Opcode: TestArity, Operands: [var failedOuter, var sized, var outerArity] }
                || failedOuter != failed || sized != outer
                || body[start + 2] is not { Definition.Opcode: GetTupleElement, Operands: [var parent, var field, var child] }
                || parent != outer || child != inner || field.Value >= outerArity.Value
                || body[start + 3] is not { Definition.Opcode: IsTuple, Operands: [var failedInner, var testedInner] }
                || failedInner != failed || testedInner != inner
                || body[start + 4] is not { Definition.Opcode: TestArity, Operands: [var failure, var checkedInner, var innerArity] }
                || failure != failed || checkedInner != inner
                || body[start + 5] is not { Definition.Opcode: Allocate, Operands: [_, { Value: var live }] }
                || live != 2
                || body[start + 6] is not
                {
                    Definition.Opcode: Move,
                    Operands: [var innerSource, { Kind: BeamOperandParameters.Y, TypeIndex: null } savedInner]
                }
                || innerSource != inner
                || body[start + 7] is not
                {
                    Definition.Opcode: Move,
                    Operands: [var outerSource, { Kind: BeamOperandParameters.Y, TypeIndex: null } savedOuter]
                }
                || outerSource != outer || savedOuter == savedInner)
            {
                continue;
            }

            int prefix = start + 8;
            int innerStart = prefix;
            while (innerStart < body.Count && body[innerStart] is
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var source, var element, { Kind: BeamOperandParameters.Y, TypeIndex: null } slot]
                }
                && source == savedOuter && element.Value < outerArity.Value
                && slot != savedOuter && slot != savedInner)
            {
                innerStart++;
            }

            int end = innerStart;
            while (end < body.Count && body[end] is
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var innerInput, var innerField, { Kind: BeamOperandParameters.X, TypeIndex: null } target]
                }
                && innerInput == savedInner && innerField.Value == end - innerStart && innerField.Value < innerArity.Value
                && target.Value > inner.Value)
            {
                end++;
            }

            if (prefix == innerStart || end == innerStart || end >= body.Count || end - innerStart != innerArity.Value)
            {
                continue;
            }

            // Both arity checks dominate these reads. Keep the saved carriers
            // for later blocks, and read the still-live original X registers here.
            output.Write(code.Span[copied..body[prefix].Offset]);
            WriteReads(innerStart, end, inner);
            WriteReads(prefix, innerStart, outer);
            copied = body[end].Offset;
            start = end - 1;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void WriteReads(int first, int last, BeamOperand source)
        {
            for (int index = first; index < last; index++)
            {
                int operand = body[index].Offset + 1;
                var cursor = new BeamCursor(code[operand..]);
                _ = BeamCompactReader.Read(cursor);
                output.WriteByte(GetTupleElement);
                WriteRegister(output, source);
                output.Write(code.Span[(operand + cursor.Position)..body[index + 1].Offset]);
            }
        }
    }
}
