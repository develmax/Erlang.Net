using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private (ReadOnlyMemory<byte> Code, int LabelCount)? PlaceColdCheckedCaseExit(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(IsTaggedTuple)
            || !code.Span.Contains(CaseEnd) || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body }
            || RewriteColdCheckedCaseExit(code, body) is not { } rewritten
            || OrderFinalPhysicalLabelsCore(
                rewritten,
                labelCount,
                formMultiKeySelections: false,
                relocateOnly: true
            ) is not { } ordered)
        {
            return null;
        }

        return (RebuildLineTable(ordered.Code.ToArray(), ordered.LabelCount), ordered.LabelCount);
    }

    private (ReadOnlyMemory<byte> Code, int LabelCount)? PlaceNestedIdentityCaseExits(
        ReadOnlyMemory<byte> code,
        int labelCount
    )
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(CaseEnd)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body }
            || RewriteNestedIdentityCaseExits(code, body) is not { } rewritten
            || OrderFinalPhysicalLabelsCore(
                rewritten,
                labelCount,
                formMultiKeySelections: false,
                relocateOnly: true
            ) is not { } ordered)
        {
            return null;
        }

        return (RebuildLineTable(ordered.Code.ToArray(), ordered.LabelCount), ordered.LabelCount);
    }

    private (ReadOnlyMemory<byte> Code, int LabelCount)? CombineTerminalTaggedCallCases(
        ReadOnlyMemory<byte> code,
        int labelCount
    )
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(IsTaggedTuple)
            || !code.Span.Contains(CaseEnd) || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        var x1 = new BeamOperand(BeamOperandParameters.X, 1);
        BeamProjectionFlow? flow = null;
        Dictionary<int, string>? names = null;
        using var output = new MemoryStream();
        int copied = 0;
        for (int first = 1; first + 6 < body.Count; first++)
        {
            if (body[first - 1].Definition.Opcode is not (LocalCall or ExternalCall)
                || body[first] is not
                {
                    Definition.Opcode: IsTaggedTuple,
                    Operands: [var retry, var firstSelector, var width, { Kind: BeamOperandParameters.Atom } firstTag]
                } || firstSelector != x0)
            {
                continue;
            }

            int second = FindNextArm(first + 1);
            if (second < 0 || second + 4 >= body.Count
                || body[second].Operands[0].Value != retry.Value
                || body[second + 1] is not
                {
                    Definition.Opcode: IsTaggedTuple,
                    Operands: [var rejected, var secondSelector, var secondWidth, { Kind: BeamOperandParameters.Atom } secondTag]
                } || secondSelector != x0 || width != secondWidth || firstTag == secondTag)
            {
                continue;
            }

            int failure = FindNextArm(second + 2);
            if (failure < 0 || failure + 1 >= body.Count || body[failure].Operands[0].Value != rejected.Value)
            {
                continue;
            }

            int reason = body[failure + 1].Definition.Opcode == Line ? failure + 2 : failure + 1;
            if (reason >= body.Count || body[reason] is not { Definition.Opcode: CaseEnd, Operands: [var failed] }
                || failed != x0)
            {
                continue;
            }

            flow ??= new BeamProjectionFlow(body);
            if (!flow.HasOnlyPredecessors(second, [first])
                || !flow.IsEntryTemporaryDead(first + 1, x1)
                || !flow.IsEntryTemporaryDead(second + 2, x1)
                || !flow.IsEntryTemporaryDead(failure, x1))
            {
                continue;
            }

            // Distinct exact tags are disjoint after the shared arity proof.
            // Neither arm nor the original case failure consumes the tag scratch.
            names ??= atoms.ToDictionary(pair => pair.Value, pair => pair.Key);
            int firstAtom = (int)firstTag.Value;
            int secondAtom = (int)secondTag.Value;
            var tags = new[] { (Atom: firstAtom, Label: labelCount++), (Atom: secondAtom, Label: (int)retry.Value) };
            Array.Sort(tags, (left, right) =>
                TermOrder.Compare(Term.A(names[left.Atom]), Term.A(names[right.Atom]), exact: true));

            output.Write(code.Span[copied..body[first].Offset]);
            Write(IsTuple, (LabelTag, (int)rejected.Value), (XRegisterTag, 0));
            Write(
                TestArity,
                (LabelTag, (int)rejected.Value),
                (XRegisterTag, 0),
                (BeamWire.UnsignedTag, (int)width.Value)
            );
            Write(
                GetTupleElement,
                (XRegisterTag, 0),
                (BeamWire.UnsignedTag, 0),
                (XRegisterTag, 1)
            );
            Write(SelectValue, (XRegisterTag, 1), (LabelTag, (int)rejected.Value));
            output.WriteByte(ExtendedListOperand);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 2 * tags.Length);
            foreach (var (atom, target) in tags)
            {
                BeamCompactWriter.Write(output, AtomTag, atom);
                BeamCompactWriter.Write(output, LabelTag, target);
            }

            Write(Label, (BeamWire.UnsignedTag, labelCount - 1));
            output.Write(code.Span[body[first + 1].Offset..body[second + 1].Offset]);
            copied = body[second + 2].Offset;
            first = failure;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return OrderFinalPhysicalLabelsCore(
            output.ToArray(),
            labelCount,
            formMultiKeySelections: false,
            relocateOnly: true
        );

        int FindNextArm(int start)
        {
            for (int index = start; index + 1 < body.Count; index++)
            {
                byte opcode = body[index].Definition.Opcode;
                if (opcode is Return or TailLocalCall or TailLocalCallWithFrame or TailExternalCall
                    or TailExternalCallWithFrame or TailDynamicApply)
                {
                    return body[index + 1].Definition.Opcode == Label ? index + 1 : -1;
                }

                if (opcode is not (Line or Move or GetTupleElement or TestHeap or PutTuple or PutList
                    or InitYRegisters or Deallocate))
                {
                    break;
                }
            }

            return -1;
        }

        void Write(byte opcode, params (int Tag, int Value)[] operands)
        {
            output.WriteByte(opcode);
            foreach (var (tag, value) in operands)
            {
                BeamCompactWriter.Write(output, tag, value);
            }
        }
    }

    private (ReadOnlyMemory<byte> Code, int LabelCount)? PlaceOwnedTupleIdentityReturns(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(SelectTupleArity)
            || !code.Span.Contains(IsTaggedTuple) || !code.Span.Contains(CaseEnd)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream(code.Length);
        BeamProjectionFlow? flow = null;
        int copied = 0;
        int entry = 0;
        for (int boundary = 0; boundary < body.Count; boundary++)
        {
            if (body[boundary].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int start = entry;
            entry = boundary + 1;
            int end = boundary;
            if (body[boundary].Definition.Opcode == FunctionInfo)
            {
                while (end > start && body[end - 1].Definition.Opcode == Line)
                {
                    end--;
                }

                if (end == start || body[--end].Definition.Opcode != Label)
                {
                    continue;
                }
            }

            int identity = end - 3;
            if (identity < start + 6 || body[identity - 1].Definition.Opcode != CaseEnd
                || body[identity] is not { Definition.Opcode: Label, Operands: [var label] }
                || body[identity + 1] is not { Definition.Opcode: Deallocate, Operands: [var frame] }
                || body[identity + 2].Definition.Opcode != Return
                || !Enumerable.Range(start, identity - start).Any(index => body[index].Definition.Opcode == SelectTupleArity))
            {
                continue;
            }

            for (int check = start + 1; check < identity - 4; check++)
            {
                if (body[check - 1].Definition.Opcode is not (LocalCall or ExternalCall)
                    || body[check] is not
                    {
                        Definition.Opcode: IsTaggedTuple,
                        Operands: [var missed, { Kind: BeamOperandParameters.X, Value.IsZero: true }, _, _]
                    } || missed.Value != label.Value)
                {
                    continue;
                }

                int next = check + 1;
                while (next < identity && body[next].Definition.Opcode is (TestHeap or GetTupleElement or PutTuple or Move or Line))
                {
                    next++;
                }

                if (next + 2 >= identity || body[next] is not { Definition.Opcode: Deallocate, Operands: [var released] }
                    || released.Value != frame.Value || body[next + 1].Definition.Opcode != Return
                    || body[next + 2].Definition.Opcode != Label)
                {
                    continue;
                }

                flow ??= new BeamProjectionFlow(body);
                if (!flow.TryGetSingleForwardTarget(check, (int)label.Value, out int target) || target != identity
                    || !flow.HasUnprotectedIncomingPath(check, start))
                {
                    continue;
                }

                // The ordinary identity return belongs to this tuple arm.
                // Keep its explicit entry with the arm and the case exit cold.
                int insertion = body[next + 2].Offset;
                output.Write(code.Span[copied..insertion]);
                output.Write(code.Span[body[identity].Offset..body[end].Offset]);
                output.Write(code.Span[insertion..body[identity].Offset]);
                copied = body[end].Offset;
                break;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return OrderFinalPhysicalLabelsCore(
            output.ToArray(),
            labelCount,
            formMultiKeySelections: false,
            relocateOnly: true
        );
    }

    private static byte[]? RewriteNestedIdentityCaseExits(ReadOnlyMemory<byte> code, IReadOnlyList<BeamInstruction> body)
    {
        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        BeamProjectionFlow? flow = null;
        using var output = new MemoryStream(code.Length);
        int copied = 0;
        int entry = 0;
        for (int boundary = 0; boundary < body.Count; boundary++)
        {
            byte opcode = body[boundary].Definition.Opcode;
            if (opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int start = entry;
            entry = boundary + 1;
            int end = boundary;
            if (opcode == FunctionInfo)
            {
                while (end > start && body[end - 1].Definition.Opcode == Line)
                {
                    end--;
                }

                if (end <= start || body[--end].Definition.Opcode != Label)
                {
                    continue;
                }
            }

            if (end < start + 17 || body[start] is not { Definition.Opcode: Label, Operands: [var function] })
            {
                continue;
            }

            for (int outer = start + 1; outer + 12 < end; outer++)
            {
                if (body[outer] is not
                    {
                        Definition.Opcode: SelectValue,
                        Operands: [var outerValue, var outerFailure, { Value: var outsideKeys }, ..]
                    } dispatch
                    || outerValue != x0 || outsideKeys < 4
                    || body[outer + 1] is not { Definition.Opcode: Label, Operands: [var nested] }
                    || !dispatch.Operands.Skip(3).Any(operand => operand.Kind == BeamOperandParameters.Label
                        && operand.Value == nested.Value))
                {
                    continue;
                }

                int inner = outer + 2;
                while (inner < end && body[inner].Definition.Opcode is not (Label or SelectValue))
                {
                    inner++;
                }

                if (inner < outer + 4 || inner + 6 >= end
                    || body[inner - 2] is not { Definition.Opcode: Line, Operands: [{ Value.Sign: > 0 }] }
                    || body[inner - 1].Definition.Opcode != ExternalCall
                    || body[inner] is not
                    {
                        Definition.Opcode: SelectValue,
                        Operands:
                        [
                            var innerValue, var innerFailure, { Value: var keyCount },
                        { Kind: BeamOperandParameters.Atom }, var first,
                        { Kind: BeamOperandParameters.Atom }, var second
                        ]
                    }
                    || innerValue != x0 || keyCount != 4 || first == second
                    || body[inner + 1] is not { Definition.Opcode: Label, Operands: [var retry] }
                    || (retry.Value != first.Value && retry.Value != second.Value)
                    || body[inner + 2] is not
                    {
                        Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.Y }, var retryArgument]
                    }
                    || retryArgument != x0
                    || body[inner + 3] is not
                    {
                        Definition.Opcode: TailLocalCallWithFrame,
                        Operands: [{ Value.IsOne: true }, var retryFunction, var frame]
                    }
                    || retryFunction.Value != function.Value || frame.Value <= 0
                    || body[inner + 4] is not { Definition.Opcode: Label, Operands: [var rejected] }
                    || rejected.Value != innerFailure.Value
                    || body[inner + 5] is not { Definition.Opcode: CaseEnd, Operands: [var failed] } || failed != x0
                    || body[inner + 6].Definition.Opcode != Label)
                {
                    continue;
                }

                int outerCold = end - 9;
                int identity = end - 6;
                int fallback = end - 3;
                BeamOperand kept = first.Value == retry.Value ? second : first;
                flow ??= new BeamProjectionFlow(body);
                if (outerCold <= inner + 6
                    || !flow.TryGetSingleForwardTarget(outer, (int)nested.Value, out int nestedEntry)
                    || nestedEntry != outer + 1
                    || !flow.TryGetSingleForwardTarget(inner, (int)retry.Value, out int retryEntry)
                    || retryEntry != inner + 1
                    || !flow.TryGetSingleForwardTarget(inner, (int)innerFailure.Value, out int innerExit)
                    || innerExit != inner + 4
                    || !flow.TryGetSingleForwardTarget(outer, (int)outerFailure.Value, out int outerExit)
                    || outerExit != outerCold
                    || !flow.TryGetSingleForwardTarget(inner, (int)kept.Value, out int identityEntry)
                    || identityEntry != identity
                    || body[outerCold + 1] is not { Definition.Opcode: Line, Operands: [{ Value.Sign: > 0 }] }
                    || body[outerCold + 2] is not { Definition.Opcode: CaseEnd, Operands: [var outerFailed] }
                    || outerFailed != x0
                    || body[identity + 1] is not { Definition.Opcode: Deallocate, Operands: [var released] }
                    || released != frame || body[identity + 2].Definition.Opcode != Return
                    || body[fallback].Definition.Opcode != Label
                    || body[fallback + 1] is not
                    {
                        Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.Atom }, var fallbackResult]
                    }
                    || fallbackResult != x0 || body[fallback + 2].Definition.Opcode != Return
                    || ReadDisjointFrameOwnership(
                        body,
                        start,
                        end,
                        trackSiblingTrimEpochs: true
                    ) is not
                    { Owners: var owners }
                    || owners[outer - start] < 0 || owners[inner - start] != owners[outer - start]
                    || owners[fallback - start] != UnframedOwner)
                {
                    continue;
                }

                // Copy the selecting call's line for the rejected value before
                // moving that exit. The return and retry already end their blocks.
                output.Write(code.Span[copied..body[inner + 1].Offset]);
                Copy(identity, fallback);
                Copy(inner + 1, innerExit);
                Copy(inner + 6, outerCold);
                Copy(fallback, end);
                Copy(innerExit, innerExit + 1);
                Copy(inner - 2, inner - 1);
                Copy(innerExit + 1, innerExit + 2);
                Copy(outerCold, identity);
                copied = body[end].Offset;
                break;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void Copy(int start, int end) => output.Write(code.Span[body[start].Offset..body[end].Offset]);
    }

    private static byte[]? RewriteColdCheckedCaseExit(ReadOnlyMemory<byte> code, IReadOnlyList<BeamInstruction> body)
    {
        if (body.Any(instruction => instruction.Definition.Opcode is DebugLine or ExecutableLine))
        {
            return null;
        }

        using var output = new MemoryStream();
        BeamProjectionFlow? flow = null;
        int copied = 0;
        int start = 0;
        for (int boundary = 0; boundary < body.Count; boundary++)
        {
            byte opcode = body[boundary].Definition.Opcode;
            if (opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int entry = start;
            start = boundary + 1;
            int end = boundary;
            if (opcode == FunctionInfo)
            {
                // The next function's label and declaration line belong to its func_info.
                while (end > entry && body[end - 1].Definition.Opcode == Line)
                {
                    end--;
                }

                if (end <= entry || body[--end].Definition.Opcode != Label)
                {
                    continue;
                }
            }

            if (end < entry + 8 || body[entry].Definition.Opcode != Label
                || !EndsBeamBlock(body[end - 1].Definition.Opcode))
            {
                continue;
            }

            int selected = -1;
            bool retainContinuation = false;
            for (int jump = entry + 2; jump + 5 < end; jump++)
            {
                if (body[jump] is not { Definition.Opcode: Jump, Operands: [var continuation] }
                    || body[jump + 1] is not { Definition.Opcode: Label, Operands: [var cold] }
                    || body[jump + 2] is not { Definition.Opcode: Line, Operands: [{ Value.Sign: > 0 }] }
                    || body[jump + 3] is not { Definition.Opcode: CaseEnd, Operands: [var failed] }
                    || body[jump + 4] is not { Definition.Opcode: Label, Operands: [var resumed] }
                    || continuation.Value != resumed.Value || !PreservesContinuationLine(jump + 5, end)
                    || FindCheckedColdOwner(
                        entry,
                        jump,
                        cold,
                        failed
                    ) is not int check)
                {
                    continue;
                }

                flow ??= new BeamProjectionFlow(body);
                if (!flow.TryGetSingleForwardTarget(check, (int)cold.Value, out int coldEntry) || coldEntry != jump + 1
                    || !flow.HasUnprotectedIncomingPath(check, entry)
                    || !flow.HasUnprotectedIncomingPath(jump, entry))
                {
                    continue;
                }

                if (selected >= 0)
                {
                    selected = -1;
                    break;
                }

                selected = jump;
                retainContinuation = !flow.TryGetSingleForwardTarget(jump, (int)resumed.Value, out _);
            }

            if (selected < 0)
            {
                continue;
            }

            // Only the early checked failure moves. The later catch retains
            // every entry and handler edge, and the exited value stays in X0.
            output.Write(code.Span[copied..body[selected].Offset]);
            output.Write(code.Span[body[selected + (retainContinuation ? 4 : 5)].Offset..body[end].Offset]);
            output.Write(code.Span[body[selected + 1].Offset..body[selected + 4].Offset]);
            copied = body[end].Offset;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        bool PreservesContinuationLine(int index, int end)
        {
            while (index < end && body[index].Definition.Opcode is Move or InitYRegisters)
            {
                index++;
            }

            return index < end && body[index] is { Definition.Opcode: Line, Operands: [{ Value.Sign: > 0 }] };
        }

        int? FindCheckedColdOwner(
            int entry,
            int jump,
            BeamOperand cold,
            BeamOperand failed
        )
        {
            for (int index = entry + 2; index < jump; index++)
            {
                if (body[index] is
                    {
                        Definition.Opcode: IsTaggedTuple,
                        Operands: [var failure, { Kind: BeamOperandParameters.X, Value.IsZero: true } carrier, _, _]
                    } && failure.Value == cold.Value && SameProjectionRegister(carrier, failed))
                {
                    return index;
                }
            }

            return null;
        }
    }
}
