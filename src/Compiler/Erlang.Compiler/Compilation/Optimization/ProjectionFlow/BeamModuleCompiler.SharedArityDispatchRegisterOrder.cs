using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? OrderSharedArityDispatchRegisters(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(SelectTupleArity)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        BeamProjectionFlow? flow = null;
        var positions = new SortedDictionary<int, (int First, int Last)>();
        var adjustedRoots = new Dictionary<int, int>();
        for (int entry = 0; entry + 4 < body.Count; entry++)
        {
            if (body[entry].Definition.Opcode != Label || body[entry + 1] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } carrier, { Value.IsZero: true },
                    { Kind: BeamOperandParameters.X, TypeIndex: null } tag]
                })
            {
                continue;
            }

            int dispatch = entry + 2;
            int firstRegister = -1;
            while (dispatch < body.Count && body[dispatch] is
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [var source, var field, { Kind: BeamOperandParameters.X, TypeIndex: null } destination]
                } && source == carrier && field.Value == dispatch - entry - 1 && destination.Value > carrier.Value)
            {
                int register = (int)destination.Value;
                if (firstRegister < 0)
                {
                    firstRegister = register;
                }

                if (register != firstRegister + dispatch - entry - 2)
                {
                    break;
                }

                dispatch++;
            }

            int fieldCount = dispatch - entry - 2;
            if (fieldCount == 0 || tag.Value != firstRegister + fieldCount || dispatch >= body.Count
                || body[dispatch] is not
                {
                    Definition.Opcode: SelectValue,
                    Operands: [var tested, { Kind: BeamOperandParameters.Label }, { Value: var entries }, ..]
                } || tested != tag || entries < (fieldCount == 1 ? 6 : 4)
                || !HasUnprotectedCheckedFailureRegion(body, entry, dispatch)
                || !(flow ??= new BeamProjectionFlow(body)).OwnsCheckedTupleArity(entry, carrier, fieldCount + 1)
                || flow.ReadClosedArityDispatchRegisters(dispatch, firstRegister, (int)tag.Value) is not { } region
                || region.Instructions.Any(positions.ContainsKey)
                || Enumerable.Range(entry + 1, dispatch - entry).Any(positions.ContainsKey))
            {
                continue;
            }

            // Allocate the live projection definitions in instruction order. Move only
            // the exclusive region that consumes these physical register names.
            var registerRun = (firstRegister, (int)tag.Value);
            for (int index = entry + 1; index <= dispatch; index++)
            {
                positions.Add(index, registerRun);
            }

            foreach (int index in region.Instructions)
            {
                positions.Add(index, registerRun);
            }

            foreach (int index in region.ExtendedRoots)
            {
                adjustedRoots.Add(index, (int)body[index].Operands[^1].Value + 1);
            }
        }

        var edits = new List<CodeEdit>();
        foreach (var (index, (first, last)) in positions)
        {
            int start = body[index].Offset + 1;
            var cursor = new BeamCursor(code[start..body[index + 1].Offset]);
            while (cursor.Remaining != 0)
            {
                int from = start + cursor.Position;
                BeamCompactValue operand = BeamCompactReader.Read(cursor);
                if (operand.WireTag == XRegisterTag && operand.Value >= first && operand.Value <= last)
                {
                    edits.Add(new(
                        from,
                        start + cursor.Position,
                        XRegisterTag,
                        operand.Value == last ? first : (int)operand.Value + 1
                    ));
                }

                if (cursor.Remaining == 0 && adjustedRoots.TryGetValue(index, out int roots))
                {
                    edits.Add(new(
                        from,
                        start + cursor.Position,
                        BeamWire.UnsignedTag,
                        roots
                    ));
                }
            }
        }

        return ApplyDuplicatedFrameReadEdits(code, edits);
    }

    private sealed partial class BeamProjectionFlow
    {
        internal bool OwnsCheckedTupleArity(int entry, BeamOperand carrier, int arity)
        {
            if (predecessors[entry] is not [var select] || select >= entry || body[select] is not
                {
                    Definition.Opcode: SelectTupleArity, Operands: [var input, _, _, ..]
                } owner || !SameProjectionRegister(input, carrier))
            {
                return false;
            }

            var label = body[entry].Operands[0];
            for (int index = 3; index + 1 < owner.Operands.Count; index += 2)
            {
                if (owner.Operands[index].Value == arity && owner.Operands[index + 1].Value == label.Value)
                {
                    return true;
                }
            }

            return false;
        }

        internal (HashSet<int> Instructions, List<int> ExtendedRoots)? ReadClosedArityDispatchRegisters(int dispatch, int first, int last)
        {
            var operands = body[dispatch].Operands;
            if (!TryGetForwardLabel(dispatch, (int)operands[1].Value, out int fallback)
                || Enumerable.Range(first, last - first + 1).Any(register =>
                    !IsEntryTemporaryDead(fallback, new BeamOperand(BeamOperandParameters.X, register))))
            {
                return null;
            }

            var pending = new Stack<int>();
            for (int index = 3; index + 1 < operands.Count; index += 2)
            {
                if (operands[index].Kind != BeamOperandParameters.Atom
                    || !TryGetSingleForwardTarget(dispatch, (int)operands[index + 1].Value, out int arm)
                    || arm == fallback)
                {
                    return null;
                }

                pending.Push(arm);
            }

            var region = new HashSet<int>();
            var extendedRoots = new List<int>();
            bool clearsRun = false;
            while (pending.TryPop(out int index))
            {
                if (index == fallback || region.Contains(index))
                {
                    continue;
                }

                BeamInstruction instruction = body[index];
                byte opcode = instruction.Definition.Opcode;
                if (opcode is LocalCall or ExternalCall or TailLocalCall or TailLocalCallWithFrame
                    or TailExternalCall or TailExternalCallWithFrame)
                {
                    if (instruction.Operands[0].Value > first)
                    {
                        return null;
                    }

                    continue;
                }

                if (opcode == Return)
                {
                    continue;
                }

                if (opcode is Allocate or AllocateHeap or TestHeap)
                {
                    int live = (int)instruction.Operands[^1].Value;
                    if (live <= first)
                    {
                        clearsRun = true;
                    }
                    else if (live <= last)
                    {
                        if (last == first + 1)
                        {
                            return null;
                        }

                        // The initialized tag moves to the beginning of this prefix.
                        // A former root moves one position above its old boundary.
                        extendedRoots.Add(index);
                    }
                }

                if (!IsEntryFramePredicate(opcode) && opcode is not
                        (Label or Line or Jump or SelectValue or SelectTupleArity or Move or Swap or GetTupleElement
                        or GetList or GetHead or GetTail or PutList or PutTuple or InitYRegisters
                        or Allocate or AllocateHeap or TestHeap or TrimFrame or Deallocate)
                    || successors[index].Length == 0 || successors[index].Any(target => target <= index))
                {
                    return null;
                }

                region.Add(index);
                foreach (int target in successors[index])
                {
                    pending.Push(target);
                }
            }

            // Match the lowest free register for the earlier tag definition.
            // Keep the permutation within the selector's exclusive live range.
            // A collection that clears the entire run can leave the old tag
            // uninitialized when a later collection extends a partial prefix.
            return (!clearsRun || extendedRoots.Count == 0) && region.All(index => predecessors[index].All(source => source == dispatch || region.Contains(source)))
                ? (region, extendedRoots)
                : null;
        }
    }
}
