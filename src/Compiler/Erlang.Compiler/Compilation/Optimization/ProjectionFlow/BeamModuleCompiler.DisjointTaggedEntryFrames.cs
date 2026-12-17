using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static EntryFramePlacement? PlanDisjointTaggedEntryFrames(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int allocation,
        int end,
        ref BeamProjectionFlow? flow
    )
    {
        if (start == 0 || allocation != start + 1 || allocation + 3 >= end
            || body[start - 1] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, var formals] }
            || body[allocation] is not
            {
                Definition.Opcode: Allocate,
                Operands: [{ Value.Sign: > 0 } width, { Value.Sign: > 0 } live]
            }
            || live.Value > formals.Value)
        {
            return null;
        }

        // Model the setup exactly. In particular, initialization kills an
        // earlier spill to the same slot.
        var saved = new Dictionary<int, int>();
        int check = allocation + 1;
        for (; check < end; check++)
        {
            BeamInstruction instruction = body[check];
            if (instruction is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X } source, { Kind: BeamOperandParameters.Y } target]
                } && source.Value < live.Value && target.Value < width.Value)
            {
                saved[(int)target.Value] = (int)source.Value;
            }
            else if (instruction.Definition.Opcode == InitYRegisters)
            {
                foreach (BeamOperand slot in instruction.Operands.Skip(1))
                {
                    saved.Remove((int)slot.Value);
                }
            }
            else
            {
                break;
            }
        }

        int afterTests = check;
        if (check + 1 >= end || body[check].Operands is not
            [{ Kind: BeamOperandParameters.Label, Value.Sign: > 0 } rejected, ..])
        {
            return null;
        }

        if (body[check].Definition.Opcode == IsTaggedTuple)
        {
            if (body[check].Operands is not [_, var selector,
                { Kind: BeamOperandParameters.Unsigned, Value.Sign: > 0 }, { Kind: BeamOperandParameters.Atom }]
                || !IsOriginalRegister(selector))
            {
                return null;
            }

            afterTests++;
        }
        else
        {
            while (afterTests < end && IsPureGuard(body[afterTests]))
            {
                afterTests++;
            }

            if (afterTests - check < 2)
            {
                return null;
            }
        }

        if (afterTests >= end
            || ReadDisjointFrameOwnership(
                body,
                start,
                end,
                trackSiblingTrimEpochs: afterTests - check == 1
            ) is not { } ownership
            || ownership.Owners[check - start] != allocation)
        {
            return null;
        }

        flow ??= new BeamProjectionFlow(body);
        int split = afterTests - 1;
        if (!flow.TryGetForwardLabel(split, (int)rejected.Value, out int fallback)
            || fallback <= afterTests || fallback + 1 >= end
            || !flow.HasOnlyPredecessors(fallback, Enumerable.Range(check, afterTests - check).ToArray())
            || ownership.Owners[afterTests - start] != allocation
            || ownership.Owners[fallback - start] != allocation
            || !flow.HasDisjointCallingArms(
                split,
                afterTests,
                fallback,
                end,
                EntryFrameFailureLabel(body, start)
            ))
        {
            return null;
        }

        // Test the original inputs before either independent arm needs a frame.
        return new(
            check,
            saved,
            Enumerable.Range(check, afterTests - check).ToHashSet(),
            new Dictionary<int, int>
            {
                [afterTests] = (int)live.Value,
                [fallback + 1] = (int)live.Value
            },
            new Dictionary<int, int>(),
            new Dictionary<int, (int Slot, int Register)[]>()
        );

        bool IsOriginalRegister(BeamOperand operand) => operand.Kind switch
        {
            BeamOperandParameters.X => operand.Value < live.Value,
            BeamOperandParameters.Y => saved.ContainsKey((int)operand.Value),
            _ => false
        };

        bool IsPureGuard(BeamInstruction instruction) =>
            IsEntryFramePredicate(instruction.Definition.Opcode)
            && instruction.Operands is [var failure, ..]
            && failure == rejected
            && instruction.Operands.Skip(1).All(operand => operand.Kind is
                BeamOperandParameters.Atom or BeamOperandParameters.Integer or BeamOperandParameters.Unsigned
                or BeamOperandParameters.Nil or BeamOperandParameters.LiteralValue || IsOriginalRegister(operand));
    }

    private sealed partial class BeamProjectionFlow
    {
        internal bool HasDisjointCallingArms(
            int split,
            int matched,
            int rejected,
            int end,
            int failureLabel
        )
        {
            if (predecessors[matched] is not [var incoming] || incoming != split)
            {
                return false;
            }

            var matchedBlocks = new HashSet<int>();
            var rejectedBlocks = new HashSet<int>();

            return Walk(matched, matchedBlocks) && Walk(rejected, rejectedBlocks)
                && !matchedBlocks.Overlaps(rejectedBlocks);

            bool Walk(int first, HashSet<int> visited)
            {
                var pending = new Stack<int>();
                pending.Push(first);
                bool calls = false;
                while (pending.TryPop(out int index))
                {
                    if (index <= split || index >= end)
                    {
                        return false;
                    }

                    if (!visited.Add(index))
                    {
                        continue;
                    }

                    byte opcode = body[index].Definition.Opcode;
                    calls |= opcode is LocalCall or ExternalCall or CallFun or DynamicApply;
                    // The generic flow conservatively falls through these
                    // exception exits. They leave this unprotected function.
                    if (opcode is BadRecord or Raise)
                    {
                        continue;
                    }

                    foreach (int next in successors[index])
                    {
                        if (opcode == Jump && index > first && body[index - 1].Definition.Opcode == Deallocate
                            && labels.GetValueOrDefault(failureLabel, -1) == next)
                        {
                            continue;
                        }

                        pending.Push(next);
                    }
                }

                return calls;
            }
        }
    }
}
