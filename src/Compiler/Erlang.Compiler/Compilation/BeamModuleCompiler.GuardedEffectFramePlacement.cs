using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? PlaceGuardedEffectFrames(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        BeamProjectionFlow? flow = null;
        using var output = new MemoryStream();
        int copied = 0;
        int start = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int entry = start;
            start = end + 1;
            int allocation = entry + 1;
            if (allocation >= end || body[entry].Definition.Opcode != Label
                || body[allocation].Definition.Opcode != Allocate)
            {
                continue;
            }

            int first = allocation + 1;
            while (first < end && (body[first].Definition.Opcode == InitYRegisters
                || body[first] is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X }, { Kind: BeamOperandParameters.Y }]
                }))
            {
                first++;
            }

            if (first == end || !IsEntryFramePredicate(body[first].Definition.Opcode)
                || FindGuardedEffectFramePlan(
                    body,
                    first,
                    end,
                    flow ??= new BeamProjectionFlow(body)
                ) is not { } plan)
            {
                continue;
            }

            int original = body[allocation].Offset;
            output.Write(code.Span[copied..original]);
            copied = body[first].Offset;
            ReadOnlySpan<byte> setup = code.Span[original..copied];
            var origins = plan.Origins.ToHashSet();
            for (int index = first; index < end; index++)
            {
                BeamInstruction instruction = body[index];
                if (origins.Contains(index))
                {
                    int site = instruction.Definition.Opcode == Label ? body[index + 1].Offset : instruction.Offset;
                    output.Write(code.Span[copied..site]);
                    output.Write(setup);
                    copied = site;
                }
                else if (instruction.Definition.Opcode == Deallocate
                    && plan.Owners.TryGetValue(index, out int? owner) && owner is null)
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    copied = body[index + 1].Offset;
                }
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static BeamFramePlan? FindGuardedEffectFramePlan(
        IReadOnlyList<BeamInstruction> body,
        int first,
        int end,
        BeamProjectionFlow flow
    )
    {
        var blocks = new List<BeamFrameBlock>();
        var leadingWrites = new HashSet<int>();
        for (int index = first; index < end; index++)
        {
            BeamInstruction instruction = body[index];
            byte opcode = instruction.Definition.Opcode;
            if (opcode is Allocate or AllocateHeap or TrimFrame or DebugLine or ExecutableLine
                or LoopReceive or LoopReceiveEnd or Wait or WaitTimeout or RemoveMessage or ReceiveTimeout
                or ReceiveMarkerBind or ReceiveMarkerClear or ReceiveMarkerReserve or ReceiveMarkerUse
                || instruction.Definition.Name is "recv_mark" or "recv_set")
            {
                return null;
            }

            int[] successors = flow.SuccessorsOf(index).Where(target =>
                target != index + 1 || opcode is not (BadRecord or Raise)).ToArray();
            if (successors.Any(target => target <= index || target >= end))
            {
                return null;
            }

            bool requires = EffectRequiresFrame(instruction);
            requires |= opcode == Line && index + 1 < end && EffectRequiresFrame(body[index + 1]);
            if (!requires && opcode is not (Label or Line or Jump or SelectValue or SelectTupleArity or Deallocate or Return)
                && !IsEntryFramePredicate(opcode))
            {
                leadingWrites.Add(index);
            }

            blocks.Add(new(
                index,
                successors,
                [],
                requires
            ));
        }

        if (BeamFramePlacement.Place(first, blocks) is not { } plan || plan.Origins.Count == 0
            || plan.Owners[first] is not null
            || !plan.Owners.Any(pair => pair.Value is null && body[pair.Key].Definition.Opcode == Return))
        {
            return null;
        }

        foreach (var (index, owner) in plan.Owners)
        {
            if (owner is null && leadingWrites.Contains(index) && body[index].Definition.Opcode is not
                (Move or TailLocalCall or TailExternalCall or BadMatch or BadRecord or CaseEnd or IfEnd or Raise))
            {
                return null;
            }
        }

        var reachesFrame = new HashSet<int>(plan.Origins);
        for (int index = blocks.Count - 1; index >= 0; index--)
        {
            BeamFrameBlock block = blocks[index];
            if (!block.Successors.Any(reachesFrame.Contains))
            {
                continue;
            }

            reachesFrame.Add(block.Label);
            if (leadingWrites.Contains(block.Label) && plan.Owners.TryGetValue(block.Label, out int? owner) && owner is null)
            {
                // Before a new origin, the moved spills must still see the
                // original X input and the original allocation root prefix.
                return null;
            }
        }

        return plan;

        static bool EffectRequiresFrame(BeamInstruction instruction) =>
            instruction.Definition.Opcode is TryEnter or CatchEnter or LocalCall or ExternalCall or CallFun or CallFunTyped
                or DynamicApply or TailLocalCallWithFrame or TailExternalCallWithFrame or TailDynamicApply or TestHeap
            || instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.Y);
    }
}
