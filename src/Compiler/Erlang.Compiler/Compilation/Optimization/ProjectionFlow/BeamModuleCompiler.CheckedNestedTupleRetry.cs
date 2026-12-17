using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ShareCheckedNestedTupleRetryPrefix(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(IsTaggedTuple)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        var edits = new List<CodeEdit>();
        BeamProjectionFlow? flow = null;
        for (int first = 0; first + 6 < body.Count; first++)
        {
            if (first >= 2 && body[first].Definition.Opcode == Allocate && body[first + 1].Definition.Opcode == InitYRegisters
                && TryForwardNestedRetryResult(
                    body,
                    first,
                    flow ??= new BeamProjectionFlow(body),
                    edits
                ))
            {
                first += 6;
                continue;
            }

            if (body[first] is not
                {
                    Definition.Opcode: IsTaggedTuple,
                    Operands: [{ Kind: BeamOperandParameters.Label } retryLabel,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } carrier, var width, _]
                }
                || body[first + 1] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var source, var tagField, { Kind: BeamOperandParameters.X, TypeIndex: null } scratch]
                } || source != carrier || scratch == carrier || tagField.Value >= width.Value
                || body[first + 2] is not
                {
                    Definition.Opcode: ExactEqualTest,
                    Operands: [var tagFailure, var tested, { Kind: BeamOperandParameters.Atom }]
                } || tagFailure != retryLabel || tested != scratch
                || body[first + 3] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var sameSource, var payload, var result]
                } || sameSource != carrier || result != scratch || payload == tagField || payload.Value >= width.Value
                || body[first + 4] is not { Definition.Opcode: IsTuple, Operands: [var tupleFailure, var tuple] }
                || tupleFailure != retryLabel || tuple != scratch
                || body[first + 5] is not { Definition.Opcode: TestArity, Operands: [var arityFailure, var sized, _] }
                || arityFailure != retryLabel || sized != scratch)
            {
                continue;
            }

            flow ??= new BeamProjectionFlow(body);
            if (!flow.TryGetNestedTupleRetry(first, (int)retryLabel.Value, out int retry)
                || retry + 5 >= body.Count
                || body[retry + 1] is not
                {
                    Definition.Opcode: IsTaggedTuple,
                    Operands: [{ Kind: BeamOperandParameters.Label } failed, ..]
                } || failed == retryLabel
                || !Repeats(0, skipFailure: true) || !Repeats(1, skipFailure: false)
                || !Repeats(2, skipFailure: true) || !Repeats(3, skipFailure: false)
                || body[retry + 3].Operands[0] != failed
                || !flow.TryGetForwardLabel(retry + 4, (int)failed.Value, out int final)
                || !HasUnprotectedCheckedFailureRegion(body, first, final))
            {
                continue;
            }

            // The two outer failures would fail the repeated check with
            // the identical registers. Only the nested checks retry.
            Retarget(first, (int)failed.Value);
            Retarget(first + 2, (int)failed.Value);
            edits.Add(new(
                body[retry + 1].Offset,
                body[retry + 5].Offset,
                0,
                0,
                IsRemoval: true
            ));
            first = retry + 4;

            bool Repeats(int offset, bool skipFailure)
            {
                var original = body[first + offset];
                var repeated = body[retry + 1 + offset];
                int skip = skipFailure ? 1 : 0;

                return original.Definition.Opcode == repeated.Definition.Opcode
                    && original.Operands.Skip(skip).SequenceEqual(repeated.Operands.Skip(skip));
            }
        }

        return ApplyDuplicatedFrameReadEdits(code, edits);

        void Retarget(int index, int destination)
        {
            int operand = body[index].Offset + 1;
            var cursor = new BeamCursor(code[operand..]);
            _ = BeamCompactReader.Read(cursor);
            edits.Add(new(
                operand,
                operand + cursor.Position,
                LabelTag,
                destination
            ));
        }
    }

    private static bool TryForwardNestedRetryResult(
        IReadOnlyList<BeamInstruction> body,
        int allocation,
        BeamProjectionFlow flow,
        List<CodeEdit> edits
    )
    {
        if (body[allocation] is not { Definition.Opcode: Allocate, Operands: [{ Value.IsOne: true }, _] }
            || allocation + 16 >= body.Count || body[allocation - 1].Definition.Opcode != Label
            || body[allocation - 2].Definition.Opcode != FunctionInfo
            || body[allocation + 1] is not
            {
                Definition.Opcode: InitYRegisters,
                Operands: [{ Value.IsOne: true }, { Kind: BeamOperandParameters.Y, Value.IsZero: true } slot]
            })
        {
            return false;
        }

        int producer = SkipLine(allocation + 2);
        int outer = producer + 3;
        if (body[producer].Definition.Opcode is not (LocalCall or ExternalCall)
            || body[producer + 1] is not
            { Definition.Opcode: IsTaggedTuple, Operands: [var missing, var result, var size, _] }
            || !IsBareX0(result) || !Projects(
                producer + 2,
                result,
                size,
                slot
            )
            || body[outer] is not
            { Definition.Opcode: IsTaggedTuple, Operands: [var retry, var tested, var width, var tag] }
            || tested != slot || body[outer + 1] is not
            { Definition.Opcode: GetTupleElement, Operands: [_, _, { Kind: BeamOperandParameters.X, Value.IsOne: true } child] }
            || !Projects(
                outer + 1,
                slot,
                width,
                child
            )
            || body[outer + 2] is not
            { Definition.Opcode: IsTaggedTuple, Operands: [var same, var nested, var fields, _] }
            || same != retry || nested != child || !Projects(
                outer + 3,
                child,
                fields,
                result
            )
            || !Projects(
                outer + 4,
                child,
                fields,
                child
            ))
        {
            return false;
        }

        int tail = SkipLine(outer + 5);
        int fallback = tail + 1;
        if (fallback + 8 >= body.Count || body[tail] is not
            { Definition.Opcode: TailLocalCallWithFrame or TailExternalCallWithFrame, Operands: [var arity, _, { Value.IsOne: true }] }
            || arity.Value != 2 || !flow.OwnsNestedRetry(outer, (int)retry.Value, fallback)
            || body[fallback + 1] is not
            { Definition.Opcode: IsTaggedTuple, Operands: [var invalid, var again, var repeated, var discriminator] }
            || again != slot || repeated != width || discriminator != tag
            || !IsMove(body[fallback + 2], slot, result)
            || body[fallback + 3] is not { Definition.Opcode: Deallocate, Operands: [{ Value.IsOne: true }] }
            || body[fallback + 4].Definition.Opcode != Return
            || !flow.TryGetSingleForwardTarget(fallback + 1, (int)invalid.Value, out int reject)
            || reject != fallback + 5 || !IsMove(body[reject + 1], slot, result))
        {
            return false;
        }

        int error = SkipLine(reject + 2);
        if (error + 2 >= body.Count || body[error] is not { Definition.Opcode: CaseEnd, Operands: [var failed] }
            || failed != result || !flow.TryGetSingleForwardTarget(producer + 1, (int)missing.Value, out int bad)
            || bad != error + 1 || SkipLine(bad + 1) >= body.Count
            || body[SkipLine(bad + 1)] is not { Definition.Opcode: BadMatch, Operands: [var unmatched] }
            || unmatched != result)
        {
            return false;
        }

        // Only rejection of the nested tag can reach the identity return.
        // On an outer mismatch the retry necessarily fails, so transfer to
        // case_end with X0 intact. No projection lives across a call.
        edits.Add(new(
            body[allocation].Offset + 1,
            body[allocation].Offset + 1 + CompactRegisterCountWidth(1),
            BeamWire.UnsignedTag,
            0
        ));
        Remove(allocation + 1, allocation + 2);
        int destination = body[outer].Offset - CompactRegisterCountWidth(0);
        edits.Add(new(
            destination,
            body[outer].Offset,
            XRegisterTag,
            0
        ));
        int label = body[outer].Offset + 1;
        int source = label + CompactRegisterCountWidth((int)retry.Value);
        edits.Add(new(
            label,
            source,
            LabelTag,
            (int)invalid.Value
        ));
        edits.Add(new(
            source,
            source + CompactRegisterCountWidth(0),
            XRegisterTag,
            0
        ));
        int read = body[outer + 1].Offset + 1;
        edits.Add(new(
            read,
            read + CompactRegisterCountWidth(0),
            XRegisterTag,
            0
        ));
        int end = body[fallback].Offset;
        edits.Add(new(
            end - CompactRegisterCountWidth(1),
            end,
            BeamWire.UnsignedTag,
            0
        ));
        Remove(fallback + 1, fallback + 3);
        edits.Add(new(
            body[fallback + 3].Offset + 1,
            body[fallback + 4].Offset,
            BeamWire.UnsignedTag,
            0
        ));
        Remove(reject + 1, reject + 2);

        return true;

        int SkipLine(int index) => body[index].Definition.Opcode == Line ? index + 1 : index;

        bool Projects(
            int index,
            BeamOperand input,
            BeamOperand count,
            BeamOperand output
        ) =>
            body[index] is { Definition.Opcode: GetTupleElement, Operands: [var from, var field, var to] }
            && from == input && field.Value < count.Value && to == output;

        void Remove(int start, int stop) => edits.Add(new(
            body[start].Offset,
            body[stop].Offset,
            0,
            0,
            IsRemoval: true
        ));
    }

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

    private sealed partial class BeamProjectionFlow
    {
        internal bool OwnsNestedRetry(int first, int label, int retry) =>
            TryGetForwardLabel(first + 2, label, out int target) && target == retry
            && predecessors[target] is [var outer, var nested] && outer == first && nested == first + 2;

        internal bool TryGetNestedTupleRetry(int first, int label, out int retry) =>
            TryGetForwardLabel(first + 5, label, out retry)
            && predecessors[retry] is [var tag, var literal, var tuple, var arity]
            && tag == first && literal == first + 2 && tuple == first + 4 && arity == first + 5;
    }
}
