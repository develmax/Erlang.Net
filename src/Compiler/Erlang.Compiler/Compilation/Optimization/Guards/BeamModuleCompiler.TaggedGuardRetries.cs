using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // beam_ssa_dead:shortcut and beam_ssa_opt:cse_successors. At this point
    // values have physical homes, so a repeated test additionally needs proof
    // that replaying its reads would leave every register unchanged.
    private byte[]? ShareMatchFailurePrefixes(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        BeamProjectionFlow? flow = null;
        var edits = new List<CodeEdit>();
        int consumed = 0;
        for (int retry = 0; retry + 2 < body.Count; retry++)
        {
            if (body[retry] is not { Definition.Opcode: Label, Operands: [var label] }
                || !IsEntryFramePredicate(body[retry + 1].Definition.Opcode)
                || body[retry + 1].Operands[0] is not { Kind: BeamOperandParameters.Label } reject
                || label.Value == reject.Value)
            {
                continue;
            }

            flow ??= new BeamProjectionFlow(body);
            var incoming = flow.PredecessorsOf(retry);
            if (incoming.Count < 2 || incoming[0] < consumed || incoming[^1] >= retry - 1
                || !flow.TryGetForwardLabel(retry + 1, (int)reject.Value, out int next)
                || !TryShareMatchTests(
                    body,
                    incoming,
                    retry,
                    next,
                    edits,
                    code,
                    out int end
                ))
            {
                continue;
            }

            consumed = end;
            retry = end - 1;
        }

        return ApplyDuplicatedFrameReadEdits(code, edits);
    }

    private static bool TryShareMatchTests(
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<int> incoming,
        int retry,
        int reject,
        List<CodeEdit> edits,
        ReadOnlyMemory<byte> code,
        out int end
    )
    {
        end = 0;
        int first = incoming[0];
        int last = incoming[^1];
        int repeated = retry + 1;
        if (body[first].Definition.Opcode != body[repeated].Definition.Opcode)
        {
            return false;
        }

        // Match in lockstep up to a divergence. Only proven, side-effect-free
        // projections can occur between the tests. Reject conflicting operands.
        int common = 0;
        int throughTest = 0;
        while (first + common < last && repeated + common < reject)
        {
            BeamInstruction original = body[first + common];
            BeamInstruction copy = body[repeated + common];
            byte opcode = original.Definition.Opcode;
            if (opcode != copy.Definition.Opcode)
            {
                break;
            }

            if (opcode == GetTupleElement)
            {
                if (!original.Operands.SequenceEqual(copy.Operands))
                {
                    break;
                }
            }
            else if (IsEntryFramePredicate(opcode))
            {
                if (copy.Operands[0] != body[repeated].Operands[0]
                    || !original.Operands.Skip(1).SequenceEqual(copy.Operands.Skip(1)))
                {
                    return false;
                }

                throughTest = common + 1;
            }
            else
            {
                break;
            }

            common++;
        }

        if (throughTest == 0 || !HasUnprotectedCheckedFailureRegion(body, first, reject))
        {
            return false;
        }

        // If tests use projected fields, replay the entire agreed projection
        // sequence in the proof. A later read can replace their scratch slot.
        // Leave independent reads to the projection pass.
        for (int offset = 0; offset < throughTest; offset++)
        {
            if (body[first + offset].Definition.Opcode == GetTupleElement)
            {
                throughTest = common;
                break;
            }
        }

        // Every incoming edge must be a failed predicate on this straight-line
        // path. A jump, join, allocation, call or an unproved read ends the proof.
        var widths = new Dictionary<BeamOperand, int>();
        var inputs = new HashSet<BeamOperand>();
        var outputs = new HashSet<BeamOperand>();
        int edge = 0;
        for (int index = first; index <= last; index++)
        {
            BeamInstruction step = body[index];
            int offset = index - first;
            if (step.Definition.Opcode == Line)
            {
                continue;
            }

            if (IsEntryFramePredicate(step.Definition.Opcode))
            {
                if (edge >= incoming.Count || incoming[edge] != index
                    || step.Operands[0].Kind != BeamOperandParameters.Label
                    || step.Operands[0].Value != body[retry].Operands[0].Value)
                {
                    return false;
                }

                edge++;
                if (offset < throughTest)
                {
                    foreach (var operand in step.Operands.Skip(1))
                    {
                        if (operand.Kind is BeamOperandParameters.X or BeamOperandParameters.Y)
                        {
                            Read(operand);
                        }
                    }
                }

                if (step.Definition.Opcode is IsTaggedTuple or TestArity)
                {
                    widths[Bare(step.Operands[1])] = (int)step.Operands[2].Value;
                }

                continue;
            }

            if (step is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var source, var field, { Kind: BeamOperandParameters.X, TypeIndex: null } destination]
                } || !widths.TryGetValue(Bare(source), out int width) || field.Value.Sign < 0 || field.Value >= width)
            {
                return false;
            }

            widths.Remove(destination);
            if (inputs.Contains(destination) || offset >= throughTest && outputs.Contains(destination))
            {
                return false;
            }

            if (offset < throughTest)
            {
                Read(source);
                if (inputs.Contains(destination))
                {
                    return false;
                }

                outputs.Add(destination);
            }
        }

        if (edge != incoming.Count)
        {
            return false;
        }

        foreach (int index in incoming.TakeWhile(position => position < first + throughTest))
        {
            int operand = body[index].Offset + 1;
            var cursor = new BeamCursor(code[operand..]);
            _ = BeamCompactReader.Read(cursor);
            edits.Add(new CodeEdit(
                operand,
                operand + cursor.Position,
                LabelTag,
                (int)body[reject].Operands[0].Value
            ));
        }

        end = repeated + throughTest;
        edits.Add(new CodeEdit(
            body[repeated].Offset,
            body[end].Offset,
            0,
            0,
            IsRemoval: true
        ));

        return true;

        void Read(BeamOperand operand)
        {
            var register = Bare(operand);
            if (!outputs.Contains(register))
            {
                inputs.Add(register);
            }
        }

        static BeamOperand Bare(BeamOperand operand) => operand with { TypeIndex = null };
    }
}
