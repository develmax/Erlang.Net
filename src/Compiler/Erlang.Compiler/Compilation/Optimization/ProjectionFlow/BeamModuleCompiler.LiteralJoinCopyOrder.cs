using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? OrderLiteralJoinCopies(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(Jump)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        BeamProjectionFlow? flow = null;
        using var output = new MemoryStream();
        int copied = 0;
        for (int join = 3; join < body.Count; join++)
        {
            if (body[join].Offset < copied)
            {
                continue;
            }

            // Lower a literal phi to its stack home on both incoming edges.
            // X0 must die before its value can be observed on the continuation.
            if (join + 2 < body.Count && body[join].Definition.Opcode == Label
                && body[join + 1] is
                {
                    Definition.Opcode: Move, Operands:
                    [{ Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null } result,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } slot]
                }
                && body[join + 2] is { Definition.Opcode: Move, Operands: [var source, var target] }
                && target == result && IsSwapRegister(source) && !SameProjectionRegister(source, result)
                && (flow ??= new BeamProjectionFlow(body)).OtherJoinInput(join) is int input
                && body[input].Offset >= copied
                && body[input] is { Definition.Opcode: Move, Operands: [var taken, var takenResult] }
                && body[join - 1] is { Definition.Opcode: Move, Operands: [var fallthrough, var fallthroughResult] }
                && takenResult == result && fallthroughResult == result
                && IsJoinLiteral(taken) && IsJoinLiteral(fallthrough))
            {
                output.Write(code.Span[copied..body[input].Offset]);
                output.WriteByte(Move);
                WriteTupleJoinOperand(output, taken);
                WriteRegister(output, slot);
                output.Write(code.Span[body[input + 1].Offset..body[join - 1].Offset]);
                output.WriteByte(Move);
                WriteTupleJoinOperand(output, fallthrough);
                WriteRegister(output, slot);
                output.Write(code.Span[body[join].Offset..body[join + 1].Offset]);
                copied = body[join + 2].Offset;
                continue;
            }

            if (body[join - 2].Offset < copied
                || body[join].Definition.Opcode != Label
                || body[join - 2] is not
                { Definition.Opcode: Move, Operands: [var left, { Kind: BeamOperandParameters.Y, TypeIndex: null } first] }
                || body[join - 1] is not
                { Definition.Opcode: Move, Operands: [var right, { Kind: BeamOperandParameters.Y, TypeIndex: null } second] }
                || first == second || !IsJoinLiteral(left) || !IsJoinLiteral(right)
                || !(flow ??= new BeamProjectionFlow(body)).HasReversedRegisterJoinCopies(
                    join,
                    first,
                    second
                ))
            {
                continue;
            }

            // The two phi inputs define the same slots. The sibling copies
            // cannot form a dependency chain, since they read only X registers.
            // Literal copies can use the same slot order without changing a root.
            int begin = body[join - 2].Offset;
            int middle = body[join - 1].Offset;
            int end = body[join].Offset;
            output.Write(code.Span[copied..begin]);
            output.Write(code.Span[middle..end]);
            output.Write(code.Span[begin..middle]);
            copied = end;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        static bool IsJoinLiteral(BeamOperand operand) => operand.Kind is BeamOperandParameters.Atom
            or BeamOperandParameters.Integer or BeamOperandParameters.Nil or BeamOperandParameters.LiteralValue;
    }

    private sealed partial class BeamProjectionFlow
    {
        internal int? OtherJoinInput(int join)
        {
            if (predecessors[join].Count != 2 || !predecessors[join].Contains(join - 1))
            {
                return null;
            }

            int jump = predecessors[join][0] == join - 1 ? predecessors[join][1] : predecessors[join][0];

            return jump >= 1 && jump < join - 2 && body[jump].Definition.Opcode == Jump
                && predecessors[jump].Count == 1 && predecessors[jump][0] == jump - 1
                ? jump - 1
                : null;
        }

        internal bool HasReversedRegisterJoinCopies(int join, BeamOperand first, BeamOperand second)
        {
            if (!IsProjectionFlowTest(body[join - 3].Definition.Opcode)
                || predecessors[join].Count != 2)
            {
                return false;
            }

            int other = predecessors[join][0] == join - 1 ? predecessors[join][1] : predecessors[join][0];

            return other >= 2 && other < join - 3 && predecessors[join].Contains(join - 1)
                && body[other].Definition.Opcode == Jump
                && IsRegisterCopy(body[other - 2], second)
                && IsRegisterCopy(body[other - 1], first);

            static bool IsRegisterCopy(BeamInstruction instruction, BeamOperand slot) =>
                instruction is
                { Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null }, var destination] }
                && destination == slot;
        }
    }
}
