using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed class BranchStackRewrites
    {
        internal bool ValuesOnly { get; init; }

        internal Lazy<BeamProjectionFlow>? Flow { get; init; }

        internal Dictionary<(int Index, int Ordinal), int> XOperands { get; } = [];

        internal Dictionary<int, int[]> CallKills { get; } = [];

        internal Dictionary<int, int[]> ValueSites { get; } = [];

        internal HashSet<int> Removed { get; } = [];

        internal Dictionary<(int Index, int Slot), BeamOperand> Reads { get; } = [];

        internal Dictionary<int, HashSet<int>> Clears { get; } = [];

        internal HashSet<int> ExtraHeapRoots { get; } = [];
    }

    private byte[]? ReallocateComplexBranchFrames(ReadOnlyMemory<byte> code, int labelCount) =>
        RewriteBranchFrames(code, labelCount, valuesOnly: true);

    private byte[]? RewriteBranchFrames(ReadOnlyMemory<byte> code, int labelCount, bool valuesOnly)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, operands) = decoded;
        var layouts = new Dictionary<int, (int Count, int[] Slots)>();
        var rewrites = new BranchStackRewrites();
        var flow = new Lazy<BeamProjectionFlow>(() => new BeamProjectionFlow(body));
        int start = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int entry = start;
            start = end + 1;
            if (entry >= end || body[entry] is not { Definition.Opcode: Label, Operands: [var label] })
            {
                continue;
            }

            var region = Enumerable.Range(entry, end - entry);
            // Handler-aware frame passes allocate and reserve their own tags.
            // The late copy pass does not replace those frame layouts.
            if (!region.Any(index => IsEntryFramePredicate(body[index].Definition.Opcode)
                    || body[index].Definition.Opcode is SelectValue or SelectTupleArity)
                || region.Any(index => body[index].Definition.Opcode is TrimFrame or DebugLine or ExecutableLine
                    or TryEnter or CatchEnter or LoopReceive or LoopReceiveEnd or Wait or WaitTimeout or RemoveMessage or ReceiveTimeout
                    or ReceiveMarkerBind or ReceiveMarkerClear or ReceiveMarkerReserve or ReceiveMarkerUse
                    || body[index].Definition.Name is "recv_mark" or "recv_set"))
            {
                continue;
            }

            var changes = new BranchStackRewrites { ValuesOnly = valuesOnly, Flow = flow };
            var planned = PlanBranchStackSlots(
                body,
                entry,
                end,
                allowGcBifExceptionExit: true,
                allowAtomicProjectionAliasing: true,
                rewrites: changes
            );

            if (planned is not { Trim: null } layout)
            {
                continue;
            }

            layouts.Add((int)label.Value, (layout.Count, layout.Slots));
            foreach (var (index, killed) in changes.CallKills)
            {
                rewrites.CallKills.Add(index, killed);
            }

            foreach (var (index, registers) in changes.ValueSites)
            {
                rewrites.ValueSites.Add(index, registers);
            }

            foreach (var (site, register) in changes.XOperands)
            {
                rewrites.XOperands.Add(site, register);
            }

            rewrites.Removed.UnionWith(changes.Removed);
            rewrites.ExtraHeapRoots.UnionWith(changes.ExtraHeapRoots);
            foreach (var (use, operand) in changes.Reads)
            {
                rewrites.Reads.Add(use, operand);
            }

            foreach (var (index, slots) in changes.Clears)
            {
                rewrites.Clears.Add(index, slots);
            }
        }

        return layouts.Count == 0 ? null : RewriteReusedStackSlots(
            code,
            body,
            operands,
            useValueLiveness: false,
            closureEntries: null,
            atomicOnly: false,
            entriesToCompact: layouts.Keys.ToHashSet(),
            provenBranchLayouts: layouts,
            branchRewrites: rewrites
        );
    }

    private static bool TryPlanBranchStackCopies(
        IReadOnlyList<BeamInstruction> body,
        int start,
        (BigInteger Reads, BigInteger Writes, bool FallsThrough, List<int>? Targets)[] effects,
        BigInteger[] live,
        IReadOnlySet<int>? exceptional,
        BranchStackRewrites rewrites
    )
    {
        var incoming = Enumerable.Range(0, effects.Length).Select(_ => new List<int>()).ToArray();
        for (int index = 0; index < effects.Length; index++)
        {
            foreach (int successor in Successors(index))
            {
                incoming[successor].Add(index);
            }
        }

        for (int index = 0; index < effects.Length; index++)
        {
            if (body[start + index] is not
                {
                    Definition.Opcode: Move,
                    Operands: [var source, { Kind: BeamOperandParameters.Y, TypeIndex: null } destination]
                } || effects[index].Writes.IsZero)
            {
                continue;
            }

            BigInteger mask = effects[index].Writes;
            int slot = (int)destination.Value;
            if (Successors(index).All(target => (live[target] & mask).IsZero))
            {
                RemoveMove(index);
                continue;
            }

            BeamOperand? constant = IsFrameCopyLiteral(source) ? source : null;
            if (constant is null && index > 0 && incoming[index] is [var previous] && previous == index - 1
                && body[start + previous] is { Definition.Opcode: Move, Operands: [var literal, var temporary] }
                && IsFrameCopyLiteral(literal) && temporary == source)
            {
                constant = literal;
            }

            if (constant is null && source is not { Kind: BeamOperandParameters.X, TypeIndex: null }
                || HasLiveExceptionEdge(index))
            {
                continue;
            }

            var uses = new HashSet<int>();
            var heaps = new HashSet<int>();
            var region = new HashSet<int>();
            var pending = new Stack<int>();
            pending.Push(index + 1);
            bool valid = true;
            while (pending.TryPop(out int at))
            {
                if ((live[at] & mask).IsZero || region.Contains(at))
                {
                    continue;
                }

                if (at <= index || HasLiveExceptionEdge(at))
                {
                    valid = false;
                    break;
                }

                region.Add(at);
                var (reads, writes, _, targets) = effects[at];
                BeamInstruction instruction = body[start + at];
                bool used = !(reads & mask).IsZero;
                bool overwritten = !(writes & mask).IsZero;
                if (used)
                {
                    // Replacing a register operand must never replace a destination.
                    // Literal rematerialization uses the ordinary move operand domain.
                    bool moveSource = instruction is
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.Y, TypeIndex: null } read, _]
                    } && read.Value == slot;
                    if (overwritten || (constant is not null ? !moveSource
                        : !moveSource && !IsEntryFramePredicate(instruction.Definition.Opcode)
                            && instruction.Definition.Opcode is not (GetTupleElement or GetHead or GetTail or GetList
                                or PutList or PutTuple or SelectValue or SelectTupleArity)))
                    {
                        valid = false;
                        break;
                    }

                    uses.Add(at);
                }

                if (overwritten)
                {
                    if (targets?.Any(target => !(live[target] & mask).IsZero) == true)
                    {
                        valid = false;
                        break;
                    }

                    continue;
                }

                foreach (int successor in Successors(at))
                {
                    if ((live[successor] & mask).IsZero)
                    {
                        continue;
                    }

                    if (constant is null && source.Value.IsZero && instruction.Definition.Opcode == TestHeap
                        && instruction.Operands[^1].Value.IsZero)
                    {
                        // The original copy proves that X0 was initialized.
                        // Keep the value in the GC-visible prefix on this path.
                        heaps.Add(start + at);
                    }
                    else if (constant is null && !PreservesFrameCopyRegister(instruction, source))
                    {
                        valid = false;
                        break;
                    }

                    pending.Push(successor);
                }

                if (!valid)
                {
                    break;
                }
            }

            // A joining block can read X0 only when all its incoming edges
            // carried this same definition. Guard failure edges participate too.
            if (!valid || uses.Count == 0 || region.Any(at => incoming[at].Any(previous =>
                previous != index && (!region.Contains(previous) || !(effects[previous].Writes & mask).IsZero))))
            {
                continue;
            }

            // These uses already carry constraints chosen when emitting the body.
            // A late copy substitution cannot rebuild the guard's typed interval,
            // the register restore on a failure edge, or a stack copy into a join.
            if (constant is null && uses.Any(at =>
            {
                BeamInstruction use = body[start + at];

                return use.Definition.Opcode == Move && (SameProjectionRegister(use.Operands[1], source)
                        || use.Operands[1].Kind == BeamOperandParameters.Y
                            && Successors(at).Any(target => incoming[target].Count > 1))
                    || IsEntryFramePredicate(use.Definition.Opcode) && use.Operands.Any(operand =>
                        operand.Kind == BeamOperandParameters.Y && operand.Value == slot && operand.TypeIndex is not null);
            }))
            {
                return false;
            }

            // A call result loaded for a phi predecessor is a reserved
            // input to the common continuation. Other incoming edges can
            // compute the same outgoing argument in a different register.
            if (index > 0 && constant is null && source.Value.IsZero
                && IsResultCall(body[start + index - 1].Definition.Opcode)
                && uses.Any(at => body[start + at].Definition.Opcode == Move
                    && Successors(at).Any(next => body[start + next].Definition.Opcode == Jump
                        && Successors(next).Any(join => incoming[join].Count > 1))))
            {
                continue;
            }

            rewrites.ExtraHeapRoots.UnionWith(heaps);
            foreach (int at in uses)
            {
                rewrites.Reads.Add((start + at, slot), constant ?? source);
                effects[at].Reads &= ~mask;
            }

            RemoveMove(index);

            bool HasLiveExceptionEdge(int at) => exceptional?.Contains(at) == true
                && effects[at].Targets?.Any(target => !(live[target] & mask).IsZero) == true;
        }

        return true;

        IEnumerable<int> Successors(int index)
        {
            var effect = effects[index];
            if (effect.FallsThrough && index + 1 < effects.Length)
            {
                yield return index + 1;
            }

            if (effect.Targets is not null)
            {
                foreach (int target in effect.Targets)
                {
                    yield return target;
                }
            }
        }

        void RemoveMove(int index)
        {
            rewrites.Removed.Add(start + index);
            effects[index].Reads = BigInteger.Zero;
            effects[index].Writes = BigInteger.Zero;
        }
    }

    private static bool IsFrameCopyLiteral(BeamOperand operand) =>
        operand.TypeIndex is null && operand.Kind is
            BeamOperandParameters.Atom or BeamOperandParameters.Integer or BeamOperandParameters.LiteralValue;

    private static bool PreservesFrameCopyRegister(BeamInstruction instruction, BeamOperand register)
    {
        byte opcode = instruction.Definition.Opcode;
        if (opcode == TestHeap)
        {
            return instruction.Operands[^1].Value > register.Value;
        }

        if (opcode is Move or PutList or PutTuple or GetTupleElement or GetHead or GetTail or GetList)
        {
            int destination = StackAllocationDestination(instruction);

            return !SameProjectionRegister(instruction.Operands[destination], register)
                && (opcode != GetList || !SameProjectionRegister(instruction.Operands[2], register));
        }

        return opcode is Label or Line or Jump or InitYRegisters or SelectValue or SelectTupleArity or TryEnter or CatchEnter
            || IsEntryFramePredicate(opcode);
    }
}
