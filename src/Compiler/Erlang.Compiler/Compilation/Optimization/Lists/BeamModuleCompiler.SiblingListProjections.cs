using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ScheduleSiblingListProjections(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || !(code.Span.Contains(GetList) || code.Span.Contains(GetTail))
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        return RewriteSiblingListProjections(code, body);
    }

    private static byte[]? RewriteSiblingListProjections(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body
    )
    {
        using var output = new MemoryStream();
        BeamProjectionFlow? flow = null;
        int copied = 0;
        for (int test = 1; test + 3 < body.Count; test++)
        {
            if (body[test].Definition.Opcode == GetList)
            {
                copied = WriteConsumedListCursor(
                    code,
                    body,
                    test,
                    ref flow,
                    output,
                    copied
                );
                continue;
            }

            if (body[test - 1] is not
                {
                    Definition.Opcode: GetTupleElement, Operands: [var firstCarrier, var firstIndex, var firstField]
                }
                || body[test] is not
                {
                    Definition.Opcode: IsNonemptyList, Operands: [var fail, var checkedField]
                } || !SameProjectionRegister(checkedField, firstField)
                || body[test + 1] is not
                {
                    Definition.Opcode: GetList or GetTail, Operands: [var list, ..]
                } split || !SameProjectionRegister(list, firstField)
                || body[test + 2] is not
                {
                    Definition.Opcode: GetTupleElement, Operands: [var nextCarrier, var nextIndex, var nextField]
                } || !SameProjectionRegister(firstCarrier, nextCarrier) || firstIndex.Value >= nextIndex.Value
                || SameProjectionRegister(list, nextField)
                || split.Operands.Skip(1).Any(destination =>
                    SameProjectionRegister(destination, nextCarrier) || SameProjectionRegister(destination, nextField))
                || body[test + 3] is not { Definition.Opcode: IsNonemptyList, Operands: [var nextFail, var nextList] }
                || fail != nextFail || !SameProjectionRegister(nextField, nextList))
            {
                continue;
            }

            // Both projections stay on the first successful list-test edge.
            // Their writes are independent of the other projection's inputs and destinations.
            int first = body[test + 1].Offset;
            int second = body[test + 2].Offset;
            int after = body[test + 3].Offset;
            output.Write(code.Span[copied..first]);
            output.Write(code.Span[second..after]);
            output.Write(code.Span[first..second]);
            copied = after;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    // get_hd needs a separate register while the original cons is live.
    // Once get_tl consumes the cons, linear scan can reuse its register.
    // A guard can still need either version on its failure edge.
    private static int WriteConsumedListCursor(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        int split,
        ref BeamProjectionFlow? flow,
        Stream output,
        int copied
    )
    {
        if (split < 2 || body[split].Offset < copied
            || body[split] is not
            {
                Definition.Opcode: GetList, Operands: [
                { Kind: BeamOperandParameters.X, TypeIndex: null } source,
                { Kind: BeamOperandParameters.X, TypeIndex: null } head,
                { Kind: BeamOperandParameters.X, TypeIndex: null } tail]
            }
            || source.Value >= head.Value || head.Value >= tail.Value
            || body[split - 1] is not { Definition.Opcode: IsNonemptyList, Operands: [_, var input] }
            || !SameProjectionRegister(input, source)
            || body[split - 2] is not { Definition.Opcode: GetTupleElement or GetTail, Operands: [.., var field] }
            || field != source
            || body[split + 1] is not
            {
                Definition.Opcode: IsNil or IsNonemptyList, Operands: [var failure, var checkedTail]
            } test || checkedTail != tail || failure.Value.IsZero)
        {
            return copied;
        }

        bool advance = test.Definition.Opcode == IsNonemptyList;
        if (advance && (body[split + 2] is not { Definition.Opcode: GetTail, Operands: [var next, var target] }
            || next != tail || target != source))
        {
            return copied;
        }

        flow ??= new BeamProjectionFlow(body);
        if (!flow.IsBranchTemporaryDead(split + 1, source)
            || !flow.IsGuardTemporaryDeadOnFailure(split + 1, tail, preserveHeapRoots: true)
            || !flow.IsFallthroughTemporaryDead(split + (advance ? 2 : 1), tail))
        {
            return copied;
        }

        output.Write(code.Span[copied..body[split].Offset]);
        output.WriteByte(GetList);
        WriteRegister(output, source);
        WriteRegister(output, head);
        WriteRegister(output, source);
        output.WriteByte(test.Definition.Opcode);
        BeamCompactWriter.Write(output, LabelTag, failure.Value);
        WriteRegister(output, source);
        if (advance)
        {
            output.WriteByte(GetTail);
            WriteRegister(output, source);
            WriteRegister(output, source);
        }

        return body[split + (advance ? 3 : 2)].Offset;
    }
}
