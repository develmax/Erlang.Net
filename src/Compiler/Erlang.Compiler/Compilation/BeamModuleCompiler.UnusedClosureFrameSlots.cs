using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? RemoveUnusedClosureFrameSlots(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || closures.Count == 0
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, operands) = decoded;
        var entries = closures.Select(closure => MapClosureEntryLabel(closure.Entry)).ToHashSet();
        byte[]? reassigned = ReassignClosurePredicateSlots(
            code,
            body,
            operands,
            entries
        );
        if (reassigned is not null)
        {
            if (DecodeLateAtomicProjectionSlots(reassigned, labelCount) is not { } updated)
            {
                return null;
            }

            code = reassigned;
            (body, operands) = updated;
        }

        var unused = ReadUnusedClosureFrameEntries(body, entries);
        if (unused.Count == 0)
        {
            return reassigned;
        }

        return RewriteDisjointFrames(
            code,
            body,
            operands,
            atomicOnly: false,
            entriesToCompact: unused
        ) ?? reassigned;
    }

    private static byte[]? ReassignClosurePredicateSlots(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<(int Start, int End, int Slot)> operands,
        IReadOnlySet<int> entries
    )
    {
        var edits = new List<CodeEdit>();
        byte[]? patched = null;
        int cursor = 0;
        for (int info = 0; info + 14 < body.Count; info++)
        {
            if (body[info] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, var inputs] }
                || inputs.Value != 2 || body[info + 1] is not { Definition.Opcode: Label, Operands: [var entry] }
                || !entries.Contains((int)entry.Value)
                || body[info + 2] is not { Definition.Opcode: Allocate, Operands: [var width, var live] }
                || live != inputs || width.Value < 1 || width.Value > 2
                || body[info + 3].Definition.Opcode != InitYRegisters)
            {
                continue;
            }

            // Rejection transfers the original argument to the inlined
            // function_clause helper. Do not overwrite X0 until the last
            // failing check. Repeated variables add an equality edge.
            int first = info + 4;
            int slots = (int)width.Value;
            int guard = first;
            if (body[first] is not { Definition.Opcode: IsTuple, Operands: [var failed, var input] }
                || !IsBareX0(input))
            {
                continue;
            }

            BeamOperand current = input;
            while (guard + 3 < body.Count
                && body[guard] is { Definition.Opcode: IsTuple, Operands: [var retry, var tested] }
                && retry == failed && tested == current
                && body[guard + 1] is { Definition.Opcode: TestArity, Operands: [var reject, var sized, var arity] }
                && reject == failed && sized == current
                && body[guard + 2] is
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var source, var field, { Kind: BeamOperandParameters.Y, TypeIndex: null } selected]
                } && source == current && field.Value < arity.Value && selected.Value == slots - 1)
            {
                current = selected;
                guard += 3;
            }

            if (guard < first + 3 || guard + (slots == 1 ? 5 : 8) >= body.Count)
            {
                continue;
            }

            int lastRead = guard - 1;
            if (slots == 2)
            {
                if (guard + 10 >= body.Count
                    || body[guard] is not { Definition.Opcode: IsTuple, Operands: [var miss, var pair] }
                    || miss != failed || pair != current
                    || body[guard + 1] is not { Definition.Opcode: TestArity, Operands: [var fail, var sizedPair, var size] }
                    || fail != failed || sizedPair != current)
                {
                    continue;
                }

                guard += 2;
                if (body[guard] is not
                    {
                        Definition.Opcode: GetTupleElement,
                        Operands: [var tuple, var left, { Kind: BeamOperandParameters.Y, Value.IsZero: true, TypeIndex: null } binding]
                    } || tuple != current || body[guard + 1] is not
                    { Definition.Opcode: GetTupleElement, Operands: [var again, var right, var other] }
                    || again != tuple || other != current || left == right
                    || left.Value >= size.Value || right.Value >= size.Value || body[guard + 2] is not
                    { Definition.Opcode: ExactEqualTest, Operands: [var mismatch, var actual, var expected] }
                    || mismatch != failed || actual != current || expected != binding)
                {
                    continue;
                }

                current = binding;
                guard += 3;
            }

            if (body[guard] is not
                {
                    Definition.Opcode: BifTwo,
                    Operands: [{ Kind: BeamOperandParameters.Failure }, _, var value,
                    { Kind: BeamOperandParameters.X, Value.IsOne: true }, var result]
                } || value != current || result != input
                || body[guard + 1] is not { Definition.Opcode: Deallocate, Operands: [var released] }
                || released != width || body[guard + 2].Definition.Opcode != Return
                || body[guard + 3] is not { Definition.Opcode: Label, Operands: [var landing] }
                || landing.Value != failed.Value || body[guard + 4] is not
                {
                    Definition.Opcode: TailLocalCallWithFrame,
                    Operands: [{ Value.IsOne: true }, _, var tailWidth]
                } || tailWidth != width)
            {
                continue;
            }

            edits.Add(new(
                body[info + 2].Offset,
                body[first].Offset,
                0,
                0,
                IsRemoval: true
            ));
            while (cursor < operands.Count && operands[cursor].Start < body[first].Offset)
            {
                cursor++;
            }

            while (cursor < operands.Count && operands[cursor].Start < body[guard + 1].Offset)
            {
                var (from, to, slot) = operands[cursor++];
                int register = slots + 1 - slot;
                if (slots == 1 && from >= body[lastRead + 1].Offset - CompactRegisterCountWidth(0))
                {
                    register = 0;
                }

                edits.Add(new(
                    from,
                    to,
                    XRegisterTag,
                    register
                ));
            }

            edits.Add(new(
                body[guard + 1].Offset,
                body[guard + 2].Offset,
                0,
                0,
                IsRemoval: true
            ));
            int call = body[guard + 4].Offset;
            (patched ??= code.ToArray())[call] = TailLocalCall;
            int end = body[guard + 5].Offset;
            edits.Add(new(
                end - CompactRegisterCountWidth(slots),
                end,
                0,
                0,
                IsRemoval: true
            ));
            info = guard + 4;
        }

        return ApplyDuplicatedFrameReadEdits(patched ?? code, edits);
    }

    private static HashSet<int> ReadUnusedClosureFrameEntries(
        IReadOnlyList<BeamInstruction> body,
        IReadOnlySet<int> entries
    )
    {
        var selected = new HashSet<int>();
        for (int info = 0; info + 2 < body.Count; info++)
        {
            if (body[info].Definition.Opcode != FunctionInfo
                || body[info + 1] is not { Definition.Opcode: Label, Operands: [var label] }
                || !entries.Contains((int)label.Value))
            {
                continue;
            }

            int start = info + 1;
            int end = start;
            while (end < body.Count && body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                end++;
            }

            // Late closure forwarding can leave initialized slots with no
            // remaining reads. Reuse the existing frame ownership check and
            // preserve the lexical closure entry and caller continuation.
            if (ReadDisjointFrameOwnership(body, start, end) is { } owned
                && owned.Uses.Count == 1
                && owned.Uses.Values.Single().Any(used => !used))
            {
                selected.Add((int)label.Value);
            }
        }

        return selected;
    }
}
