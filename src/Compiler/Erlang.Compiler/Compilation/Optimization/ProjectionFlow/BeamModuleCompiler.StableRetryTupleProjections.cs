using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ReuseStableRetryTupleProjections(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(GetTupleElement)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        BeamProjectionFlow? flow = null;
        var edits = new List<CodeEdit>();
        int entry = -1;
        bool unprotected = false;
        for (int retry = 0; retry + 2 < body.Count; retry++)
        {
            if (body[retry].Definition.Opcode == FunctionInfo)
            {
                entry = retry + 1;
                unprotected = HasUnprotectedCheckedFailureRegion(body, entry, entry);
                continue;
            }

            if (!unprotected || retry <= entry || body[retry].Definition.Opcode != Label
                || body[retry + 1] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } carrier, _, _]
                })
            {
                continue;
            }

            // Intersect available projections on all incoming edges. Pure
            // tests can split the reads without redefining their operands.
            flow ??= new BeamProjectionFlow(body);
            var destinations = new HashSet<BeamOperand>();
            int saved = edits.Count;
            for (int index = retry + 1; index + 1 < body.Count; index++)
            {
                var instruction = body[index];
                if (instruction.Definition.Opcode == Line || IsEntryFramePredicate(instruction.Definition.Opcode))
                {
                    continue;
                }

                if (instruction.Definition.Opcode != GetTupleElement)
                {
                    break;
                }

                if (instruction.Operands is not
                    [var tuple, _, { Kind: BeamOperandParameters.X, TypeIndex: null } result]
                    || tuple != carrier || result == carrier || !destinations.Add(result)
                    || !flow.HasStableProjectionOnEveryRetryEdge(
                        entry,
                        retry,
                        instruction,
                        allowSingleGuard: true
                    ))
                {
                    // Treat the run as one parallel assignment. Never drop a
                    // partial group if one value depends on a different path.
                    edits.RemoveRange(saved, edits.Count - saved);
                    break;
                }

                edits.Add(new CodeEdit(
                    instruction.Offset,
                    body[index + 1].Offset,
                    0,
                    0,
                    IsRemoval: true
                ));
            }
        }

        return ApplyDuplicatedFrameReadEdits(code, edits);
    }

    private sealed partial class BeamProjectionFlow
    {
        internal bool HasStableProjectionOnEveryRetryEdge(
            int entry,
            int retry,
            BeamInstruction projection,
            bool allowSingleGuard = false,
            bool allowStableSelector = false
        )
        {
            if (predecessors[retry].Count == 0)
            {
                return false;
            }

            if (predecessors[retry] is [var only])
            {
                var guard = body[only];
                if (!allowSingleGuard || !IsEntryFramePredicate(guard.Definition.Opcode)
                    || guard.Operands[0].Value != body[retry].Operands[0].Value)
                {
                    return false;
                }
            }

            var carrier = projection.Operands[0];
            var result = projection.Operands[^1];
            var visited = new HashSet<int>();
            var work = new Stack<int>(predecessors[retry]);
            while (work.TryPop(out int index))
            {
                if (index <= entry || index >= retry)
                {
                    return false;
                }

                if (!visited.Add(index))
                {
                    continue;
                }

                BeamInstruction instruction = body[index];
                byte opcode = instruction.Definition.Opcode;
                if (opcode == GetTupleElement && instruction.Operands.SequenceEqual(projection.Operands))
                {
                    continue;
                }

                bool stable = opcode switch
                {
                    Move or GetHead or GetTail or GetTupleElement => !WritesProtected(instruction.Operands[^1]),
                    GetList => !WritesProtected(instruction.Operands[1]) && !WritesProtected(instruction.Operands[2]),
                    Label or Line or Jump => true,
                    SelectValue when allowStableSelector => true,
                    _ => IsEntryFramePredicate(opcode)
                };
                if (!stable || predecessors[index].Count == 0
                    || predecessors[index].Any(predecessor => predecessor >= index))
                {
                    return false;
                }

                foreach (int predecessor in predecessors[index])
                {
                    work.Push(predecessor);
                }
            }

            return true;

            bool WritesProtected(BeamOperand operand) =>
                SameProjectionRegister(operand, carrier) || SameProjectionRegister(operand, result);
        }
    }
}
