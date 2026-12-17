using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static byte[]? ReuseStackSlots(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<(int Start, int End, int Slot)> stackOperands,
        bool useValueLiveness = false,
        IReadOnlyDictionary<int, int>? closureEntries = null
    ) => RewriteReusedStackSlots(
        code,
        body,
        stackOperands,
        useValueLiveness,
        closureEntries,
        atomicOnly: false
    );

    private static byte[]? RewriteReusedStackSlots(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<(int Start, int End, int Slot)> stackOperands,
        bool useValueLiveness,
        IReadOnlyDictionary<int, int>? closureEntries,
        bool atomicOnly,
        bool nestedCheckedEntriesOnly = false,
        IReadOnlySet<int>? entriesToCompact = null,
        IReadOnlyDictionary<int, (int Count, int[] Slots)>? provenBranchLayouts = null,
        BranchStackRewrites? branchRewrites = null
    )
    {
        using var output = new MemoryStream();
        int copied = 0;
        int operand = 0;
        int start = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int entry = start;
            start = end + 1;
            if (entriesToCompact is not null
                && (entry >= end || body[entry] is not { Definition.Opcode: Label, Operands: [var label] }
                    || !entriesToCompact.Contains((int)label.Value))
                || nestedCheckedEntriesOnly && !HasNestedCheckedAtomicEntry(body, entry, end)
                || atomicOnly && !Enumerable.Range(entry, end - entry).Any(index => IsAtomicStackAliasCandidate(body[index])))
            {
                continue;
            }

            int frame = useValueLiveness
                ? FindLinearFrameSuffix(body, entry, end)
                : FindEntryFrameAllocation(body, entry, end);
            var linear = atomicOnly ? null : PlanLinearStackSlots(
                body,
                frame,
                end,
                includeUnchanged: useValueLiveness
            );
            var allocation = atomicOnly
                ? PlanAtomicProjectionStackSlots(body, entry, end)
                : linear is { } layout && !useValueLiveness
                ? (layout.Count, layout.Slots, Trim: ((int Index, int OriginalRemoved, int Kept)?)null)
                : !useValueLiveness || linear is not null
                    ? PlanBranchStackSlots(
                        body,
                        entry,
                        end,
                        linearAllocation: useValueLiveness ? frame : -1,
                        allowGcBifExceptionExit: useValueLiveness && linear is not null
                    )
                    : null;
            if (atomicOnly && allocation is null)
            {
                int suffix = FindLinearFrameSuffix(body, entry, end);
                if (PlanLinearStackSlots(
                    body,
                    suffix,
                    end,
                    includeUnchanged: true
                ) is { } linearProof
                    && PlanAtomicProjectionStackSlots(
                        body,
                        entry,
                        end,
                        linearAllocation: suffix
                    ) is { } atomic && atomic.Count < linearProof.Count)
                {
                    allocation = atomic;
                }
            }

            if (atomicOnly && allocation is null)
            {
                int suffix = FindLinearFrameSuffix(body, entry, end);
                allocation = PlanOwnedEntryBranchSlots(
                    body,
                    entry,
                    suffix,
                    end,
                    allowAtomicProjectionAliasing: true
                );
            }

            var sites = branchRewrites?.ValueSites;
            var callKills = branchRewrites?.CallKills;
            if (nestedCheckedEntriesOnly && allocation is null)
            {
                var values = new BranchStackRewrites { ValuesOnly = true };
                allocation = PlanBranchStackSlots(
                    body,
                    entry,
                    end,
                    linearAllocation: FindEntryFrameAllocation(body, entry, end),
                    allowGcBifExceptionExit: true,
                    allowAtomicProjectionAliasing: true,
                    rewrites: values
                );
                sites = values.ValueSites;
                callKills = values.CallKills;
            }

            if (!atomicOnly && useValueLiveness && allocation is null && linear is { } ordered
                && ordered.Count == body[frame].Operands[0].Value
                && Enumerable.Range(frame + 1, end - frame - 1).Any(index => body[index] is
                {
                    Definition.Opcode: GcBifOne,
                    Operands: [_, _, _, { Kind: BeamOperandParameters.X, TypeIndex: not null }, { Kind: BeamOperandParameters.Y }]
                })
                && ordered.Uses.Select(use => use.First).Distinct().Count() == ordered.Count
                && ordered.Slots.Where((slot, original) => slot != original).Any())
            {
                allocation = (ordered.Count, ordered.Slots, null);
            }
            if (!atomicOnly && useValueLiveness && allocation is null)
            {
                allocation = PlanOwnedEntryBranchSlots(
                    body,
                    entry,
                    frame,
                    end
                );
            }

            if (!atomicOnly && useValueLiveness && allocation is null)
            {
                int entryFrame = FindEntryFrameAllocation(body, entry, end);
                int arity = -1;
                bool closure = entryFrame >= 0 && closureEntries?.TryGetValue((int)body[entry].Operands[0].Value, out arity) == true;
                allocation = PlanSavedEntrySlotOrder(
                    body,
                    entryFrame,
                    end,
                    closure,
                    arity
                );
            }

            if (provenBranchLayouts?.TryGetValue((int)body[entry].Operands[0].Value, out var proven) == true)
            {
                allocation = (proven.Count, proven.Slots, null);
            }

            if (allocation is not { } plan)
            {
                continue;
            }

            for (int index = entry + 1; index < end; index++)
            {
                BeamInstruction instruction = body[index];
                int next = body[index + 1].Offset;
                if (callKills?.TryGetValue(index, out int[]? killed) == true)
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    WriteFrameInitialization(output, killed);
                    copied = instruction.Offset;
                }

                if (branchRewrites?.Removed.Contains(index) == true)
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    copied = next;
                    continue;
                }

                if (branchRewrites?.ExtraHeapRoots.Contains(index) == true)
                {
                    // The original live count is zero and occupies one compact byte.
                    output.Write(code.Span[copied..(next - CompactRegisterCountWidth(0))]);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
                    copied = next;
                    continue;
                }

                int originalShift = 0;
                int allocatedShift = 0;
                if (plan.Trim is { } trim && index >= trim.Index)
                {
                    originalShift = trim.OriginalRemoved;
                    allocatedShift = plan.Count - trim.Kept;
                    if (index == trim.Index)
                    {
                        output.Write(code.Span[copied..instruction.Offset]);
                        if (allocatedShift > 0)
                        {
                            output.WriteByte(TrimFrame);
                            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, allocatedShift);
                            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, trim.Kept);
                        }

                        copied = next;
                        continue;
                    }
                }

                if (instruction.Definition.Opcode == InitYRegisters)
                {
                    if (sites?.TryGetValue(index, out int[]? initialized) == true)
                    {
                        output.Write(code.Span[copied..instruction.Offset]);
                        if (initialized.Length > 0)
                        {
                            WriteFrameInitialization(output, initialized);
                        }

                        copied = next;
                        continue;
                    }

                    // Clearing an old slot must leave its live alias intact.
                    int[] cleared = instruction.Operands.Skip(1)
                        .Where(slot => branchRewrites?.Clears.GetValueOrDefault(index)?.Contains((int)slot.Value) != false)
                        .Select(slot => plan.Slots[(int)slot.Value + originalShift])
                        .Where(register => register >= 0 && (branchRewrites is not null || atomicOnly || useValueLiveness || linear is null || !Enumerable.Range(0, plan.Slots.Length)
                            .Any(slot => plan.Slots[slot] == register
                                && linear.Value.Uses[slot].First < index && linear.Value.Uses[slot].Last > index)))
                        .Select(register => register - allocatedShift)
                        .Distinct().Order().ToArray();
                    output.Write(code.Span[copied..instruction.Offset]);
                    if (cleared.Length != 0)
                    {
                        output.WriteByte(InitYRegisters);
                        output.WriteByte(ExtendedListOperand);
                        BeamCompactWriter.Write(output, BeamWire.UnsignedTag, cleared.Length);
                        foreach (int register in cleared)
                        {
                            BeamCompactWriter.Write(output, YRegisterTag, register);
                        }
                    }

                    copied = next;
                    continue;
                }

                int size = LinearFrameSizeOperand(instruction.Definition.Opcode);
                if (size >= 0)
                {
                    int offset = instruction.Offset + 1;
                    var cursor = new BeamCursor(code[offset..]);
                    for (int position = 0; position < size; position++)
                    {
                        _ = BeamCompactReader.Read(cursor);
                    }

                    output.Write(code.Span[copied..(offset + cursor.Position)]);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, plan.Count - allocatedShift);
                    _ = BeamCompactReader.Read(cursor);
                    copied = offset + cursor.Position;
                    if (sites?.TryGetValue(index, out int[]? initial) == true)
                    {
                        output.Write(code.Span[copied..next]);
                        if (initial.Length > 0)
                        {
                            WriteFrameInitialization(output, initial);
                        }

                        copied = next;
                    }
                    else if (branchRewrites is not null && instruction.Definition.Opcode is Allocate or AllocateHeap)
                    {
                        int[] additional = branchRewrites.Removed.Where(at => entry < at && at < end)
                            .Select(at => plan.Slots[(int)body[at].Operands[1].Value])
                            .Where(slot => slot >= 0).Distinct().Order().ToArray();
                        if (additional.Length != 0)
                        {
                            // A dropped store can have been the first initialization in this frame.
                            output.Write(code.Span[copied..next]);
                            WriteFrameInitialization(output, additional);
                            copied = next;
                        }
                    }

                    continue;
                }

                while (operand < stackOperands.Count && stackOperands[operand].Start < instruction.Offset)
                {
                    operand++;
                }

                int ordinal = 0;
                while (operand < stackOperands.Count && stackOperands[operand].Start < next)
                {
                    var (from, to, slot) = stackOperands[operand++];
                    output.Write(code.Span[copied..from]);
                    if (sites?.TryGetValue(index, out int[]? registers) == true)
                    {
                        if (branchRewrites?.XOperands.TryGetValue((index, ordinal), out int register) == true)
                        {
                            BeamCompactWriter.Write(output, XRegisterTag, register);
                        }
                        else
                        {
                            BeamCompactWriter.Write(output, YRegisterTag, registers[ordinal]);
                        }

                        ordinal++;
                    }
                    else if (branchRewrites?.Reads.TryGetValue((index, slot), out BeamOperand? replacement) == true)
                    {
                        WriteTupleJoinOperand(output, replacement);
                    }
                    else
                    {
                        BeamCompactWriter.Write(output, YRegisterTag, plan.Slots[slot + originalShift] - allocatedShift);
                    }

                    copied = to;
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

    private static (int Count, int[] Slots, (int Index, int OriginalRemoved, int Kept)? Trim)? PlanSavedEntrySlotOrder(
        IReadOnlyList<BeamInstruction> body,
        int allocation,
        int end,
        bool closure,
        int arity
    )
    {
        if (allocation < 0)
        {
            return null;
        }

        int count = (int)body[allocation].Operands[0].Value;
        int live = (int)body[allocation].Operands[^1].Value;
        if (count == 2 && HasEntrySaveAndLaterCallResult(
            body,
            allocation,
            end,
            live
        ))
        {
            // reserve_yregs groups incoming copies before in-frame definitions.
            // The assembler numbers those reserved variables in reverse order.
            return (count, [1, 0], null);
        }

        // A full closure frame can follow the evaluation order of lifted arguments.
        if (count < 2 || count > live || count >= end - allocation || (closure && count == live))
        {
            return null;
        }

        // The parameter of a lifted unary function is defined after its
        // environment. Keep the parameter-first frame when the last captured
        // value stays in X for the first call.
        bool projectedEnvironment = closure && allocation + count + 1 < end && body[allocation + count + 1] is
        {
            Definition.Opcode: GetTupleElement, Operands: [{ Kind: BeamOperandParameters.X } captured, _, _]
        } && captured.Value == count;

        if ((arity == 1 || projectedEnvironment) && live == count + 1 && body[allocation + 1] is
            {
                Definition.Opcode: Move, Operands: [
                { Kind: BeamOperandParameters.X, Value.IsZero: true },
                { Kind: BeamOperandParameters.Y, Value.IsZero: true }]
            })
        {
            return null;
        }

        var entriesBySlot = new Dictionary<int, int>(count);
        var inputs = new HashSet<int>();
        for (int index = allocation + 1; index <= allocation + count; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move, Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } input,
                    { Kind: BeamOperandParameters.Y } slot]
                }
                || input.Value >= live || slot.Value >= count
                || !inputs.Add((int)input.Value) || !entriesBySlot.TryAdd((int)slot.Value, (int)input.Value))
            {
                return null;
            }
        }

        // The lifted environment may also be the direct first call argument.
        // All ordinary parameters have already been saved by the entry plan.
        // In that case, preserve their order just as for a projected capture.
        int firstArgument = allocation + count + 1;
        if (closure && count == arity && live == arity + 1 && !inputs.Contains(arity)
            && firstArgument < end && body[firstArgument] is
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.X, TypeIndex: null } environment,
                { Kind: BeamOperandParameters.X, Value.IsZero: true }]
            } && environment.Value == arity)
        {
            return null;
        }

        for (int index = allocation + count + 1; index < end; index++)
        {
            var instruction = body[index];
            if (instruction.Definition.Opcode is Allocate or AllocateHeap or TrimFrame or TryEnter or CatchEnter
                || instruction.Definition.Name is "debug_line" or "executable_line")
            {
                return null;
            }
        }

        // A GC BIF may have overwritten an argument just before frame
        // allocation. Its result is a later SSA definition even when its X
        // register sorts before the incoming arguments. Keep the emitter's
        // reservation order for these mixed frames.
        if (allocation > 0 && body[allocation - 1] is
            {
                Definition.Opcode: GcBifTwo,
                Operands: [.., { Kind: BeamOperandParameters.X } output]
            } && inputs.Contains((int)output.Value))
        {
            return null;
        }

        // A lifted function may consume a captured value in the first
        // tuple while all formal parameters cross the call. The frame
        // already reflects their SSA copy order. Sorting by X register
        // here would interleave the arguments and the environment again.
        if (closure && arity > 0 && count > arity && live == count + 1
            && Enumerable.Range(0, arity).All(inputs.Contains)
            && body[allocation + count + 1] is { Definition.Opcode: PutTuple } tuple
            && tuple.Operands.Skip(2).Any(operand => operand.Kind == BeamOperandParameters.X
                && operand.Value >= arity && operand.Value < live && !inputs.Contains((int)operand.Value)))
        {
            return null;
        }

        // A lifted binary operation consumes a formal argument and one
        // of two captures. The saved capture and continuation parameters
        // already have their SSA order. Sorting those roots by incoming X
        // index would treat the closure environment as ordinary arguments.
        if (closure && arity > 1 && live == arity + 2 && count == arity
            && inputs.Count(input => input >= arity) == 1 && firstArgument + 2 < end
            && body[firstArgument] is
            {
                Definition.Opcode: Move, Operands: [
                { Kind: BeamOperandParameters.X } parameter,
                { Kind: BeamOperandParameters.X, Value.IsZero: true }]
            }
            && body[firstArgument + 1] is
            {
                Definition.Opcode: Move, Operands: [
                { Kind: BeamOperandParameters.X } capture,
                { Kind: BeamOperandParameters.X, Value.IsOne: true }]
            }
            && parameter.Value < arity && capture.Value >= arity && capture.Value < live
            && !inputs.Contains((int)parameter.Value) && !inputs.Contains((int)capture.Value)
            && body[firstArgument + 2] is { Definition.Opcode: ExternalCall, Operands: [var args, _] }
            && args.Value == 2)
        {
            return null;
        }

        // A lifted environment is defined before the function parameters.
        // With one captured value and the first X argument left unspilled,
        // reserve_yregs numbers the captured root first. turn_yregs reverses
        // that order, even though the environment is last in the X argument list.
        bool lifted = closure && arity > 1 && live == arity + 1 && count == arity
            && !inputs.Contains(0) && inputs.Contains(arity);

        int Root(int slot) => lifted && entriesBySlot[slot] == arity ? -1 : entriesBySlot[slot];
        var slots = new int[count];
        int destination = 0;
        foreach (int slot in entriesBySlot.Keys.OrderByDescending(Root))
        {
            slots[slot] = destination++;
        }

        if (slots.Select((slot, index) => slot == index).All(same => same))
        {
            return null;
        }

        return (count, slots, null);
    }

    private static bool HasEntrySaveAndLaterCallResult(
        IReadOnlyList<BeamInstruction> body,
        int allocation,
        int end,
        int live
    )
    {
        var later = new BeamOperand(BeamOperandParameters.Y, 1);
        if (allocation + 3 >= end || body[allocation + 1] is not
            {
                Definition.Opcode: InitYRegisters, Operands: [{ Value.IsOne: true }, var cleared]
            }
            || cleared != later || body[allocation + 2] is not
            {
                Definition.Opcode: Move,
                Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } source,
                { Kind: BeamOperandParameters.Y, Value.IsZero: true, TypeIndex: null }]
            } || source.Value >= live)
        {
            return false;
        }

        bool found = false;
        for (int index = allocation + 3; index < end; index++)
        {
            var instruction = body[index];
            if (instruction.Definition.Opcode is Allocate or AllocateHeap or TrimFrame or TryEnter or CatchEnter
                or TryEnd or TryCase or CatchEnd or DebugLine or ExecutableLine)
            {
                return false;
            }

            if (!found && instruction.Operands.Any(operand => SameProjectionRegister(operand, later)))
            {
                if (instruction is not
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null }, var saved]
                    }
                    || saved != later || body[index - 1].Definition.Opcode is not (LocalCall or ExternalCall))
                {
                    return false;
                }

                found = true;
            }
        }

        return found;
    }

    private static (int Count, int[] Slots, (int Index, int OriginalRemoved, int Kept)? Trim)? PlanOwnedEntryBranchSlots(
        IReadOnlyList<BeamInstruction> body,
        int entry,
        int frame,
        int end,
        bool allowAtomicProjectionAliasing = false
    )
    {
        if (frame <= entry + 1 || body[frame].Operands[0].Value < 2)
        {
            return null;
        }

        int ownFailure = EntryFrameFailureLabel(body, entry);
        bool needsOwnership = false;
        bool hasBadMatch = false;
        for (int index = entry + 1; index < frame; index++)
        {
            BeamInstruction instruction = body[index];
            if (allowAtomicProjectionAliasing && instruction is
                {
                    Definition.Opcode: BadMatch,
                    Operands: [{ Kind: BeamOperandParameters.X }]
                })
            {
                hasBadMatch = true;
                continue;
            }

            if (!IsOwnedEntryPrefixInstruction(instruction))
            {
                return null;
            }

            byte opcode = instruction.Definition.Opcode;
            needsOwnership |= opcode == Move
                || opcode is not (TailLocalCall or TailExternalCall)
                    && instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.Label
                        && operand.Value != ownFailure);
        }

        if (!needsOwnership || allowAtomicProjectionAliasing && !hasBadMatch
            || ReadDisjointFrameOwnership(body, entry, end) is not { } ownership
            || ownership.Uses.Count != 1 || ownership.Owners[frame - entry] != UnframedOwner)
        {
            return null;
        }

        for (int index = entry + 1; index < end; index++)
        {
            BeamInstruction instruction = body[index];
            byte opcode = instruction.Definition.Opcode;
            if (opcode is TryEnter or CatchEnter or TryEnd or TryCase or CatchEnd or TryCaseEnd or TrimFrame or Raise
                || instruction.Definition.Name is "debug_line" or "executable_line")
            {
                return null;
            }

            if (index == frame)
            {
                continue;
            }

            int owner = ownership.Owners[index - entry];
            if (owner != frame && (LinearFrameSizeOperand(opcode) >= 0
                    || instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.Y))
                || owner == UnframedOwner && index > frame
                    && !(IsOwnedEntryPrefixInstruction(instruction)
                        || opcode is TestHeap or PutTuple or PutList or BadMatch or BadRecord or CaseEnd or IfEnd)
                || owner == frame && opcode is not (LocalCall or TailLocalCall or TailLocalCallWithFrame)
                    && instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.Label
                        && operand.Value == ownFailure))
            {
                // The emitter visits even unreachable instructions. Only owned sites may change
                // stack operands or widths, and naked exits must never acquire a framed edge.
                return null;
            }
        }

        // A matched prefix can end in a frameless badmatch while its success
        // continuation still needs the same atomic projection reuse as an entry frame.
        return allowAtomicProjectionAliasing
            ? PlanAtomicProjectionStackSlots(
                body,
                entry,
                end,
                linearAllocation: frame
            )
            : PlanBranchStackSlots(
                body,
                entry,
                end,
                linearAllocation: frame
            );
    }

    private static bool IsOwnedEntryPrefixInstruction(BeamInstruction instruction)
    {
        byte opcode = instruction.Definition.Opcode;

        return (opcode is Label or Line or Jump or Return or TailLocalCall or TailExternalCall
                || opcode == Move && instruction.Operands[^1].Kind == BeamOperandParameters.X
                || IsEntryFramePredicate(opcode) || IsUnframedEntryProjection(instruction))
            && instruction.Operands.All(operand => operand.Kind != BeamOperandParameters.Y);
    }

    private static int FindLinearFrameSuffix(IReadOnlyList<BeamInstruction> body, int entry, int end)
    {
        if (entry >= end || body[entry].Definition.Opcode != Label)
        {
            return -1;
        }

        for (int index = entry + 1; index < end; index++)
        {
            var instruction = body[index];
            if (instruction.Definition.Opcode is Allocate or AllocateHeap)
            {
                return index;
            }

            if (LinearFrameSizeOperand(instruction.Definition.Opcode) >= 0
                || instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.Y))
            {
                return -1;
            }
        }

        return -1;
    }

    private static (int Count, int[] Slots, (int First, int Last)[] Uses)? PlanLinearStackSlots(
        IReadOnlyList<BeamInstruction> body,
        int allocation,
        int end,
        bool includeUnchanged = false
    )
    {
        if (allocation < 0)
        {
            return null;
        }

        int frame = (int)body[allocation].Operands[0].Value;
        if (frame < 2 || frame > BeamOperandParameters.MaximumRegister)
        {
            return null;
        }

        var used = new (int First, int Last)[frame];
        Array.Fill(used, (-1, -1));
        var defined = new bool[frame];
        bool released = false;
        bool terminal = false;
        for (int index = allocation + 1; index < end; index++)
        {
            BeamInstruction instruction = body[index];
            byte opcode = instruction.Definition.Opcode;
            if (opcode is Label or Line)
            {
                // The next function's info label follows the terminal instruction.
                // Earlier labels could allow a branch to bypass the allocation.
                if (includeUnchanged && opcode == Label && !terminal)
                {
                    return null;
                }

                continue;
            }

            if (terminal || opcode is Allocate or AllocateHeap or TrimFrame or CatchEnter or TryEnter
                || opcode is RemoveMessage or ReceiveTimeout or LoopReceive or LoopReceiveEnd or Wait or WaitTimeout
                || instruction.Definition.Name == "debug_line"
                || opcode is not (LocalCall or TailLocalCall or TailLocalCallWithFrame)
                    && instruction.Operands.Any(operand => operand.Kind == BeamOperandParameters.Label
                        && (!operand.Value.IsZero || opcode is not (GcBifOne or GcBifTwo or GcBifThree))))
            {
                return null;
            }

            int frameOperand = LinearFrameSizeOperand(opcode);
            if (frameOperand >= 0)
            {
                if (released || instruction.Operands[frameOperand].Value != frame)
                {
                    return null;
                }

                released = true;
            }

            terminal = EndsBeamBlock(opcode) || opcode == IfEnd;
            if (instruction.Operands.All(operand => operand.Kind != BeamOperandParameters.Y))
            {
                continue;
            }

            if (released)
            {
                return null;
            }

            if (opcode == InitYRegisters)
            {
                foreach (var slot in instruction.Operands.Skip(1))
                {
                    if (slot.Value >= frame)
                    {
                        return null;
                    }

                    defined[(int)slot.Value] = false;
                }

                continue;
            }

            int destination = StackAllocationDestination(instruction);
            if (destination == int.MinValue && !IsEntryFramePredicate(opcode))
            {
                return null;
            }

            for (int position = 0; position < instruction.Operands.Count; position++)
            {
                var register = instruction.Operands[position];
                if (register.Kind != BeamOperandParameters.Y)
                {
                    continue;
                }

                int slot = (int)register.Value;
                bool writes = position == destination || opcode == GetList && position == 2;
                // Sources read the old values, including a source that also appears as a destination.
                if (slot >= frame || !writes && !defined[slot])
                {
                    return null;
                }

                used[slot] = (used[slot].First < 0 ? index : used[slot].First, index);
            }

            if (destination >= 0 && instruction.Operands[destination] is { Kind: BeamOperandParameters.Y } written)
            {
                defined[(int)written.Value] = true;
            }

            if (opcode == GetList && instruction.Operands[2] is { Kind: BeamOperandParameters.Y } tail)
            {
                defined[(int)tail.Value] = true;
            }
        }

        if (!released || !terminal)
        {
            return null;
        }

        var slots = new int[frame];
        Array.Fill(slots, -1);
        var last = new List<int>();
        foreach (int slot in Enumerable.Range(0, frame).Where(slot => used[slot].First >= 0).OrderBy(slot => used[slot].First))
        {
            int register = last.FindIndex(endOfUse => endOfUse < used[slot].First);
            if (register < 0)
            {
                register = last.Count;
                last.Add(used[slot].Last);
            }
            else
            {
                last[register] = used[slot].Last;
            }

            slots[slot] = register;
        }

        if (last.Count == 0 || !includeUnchanged && last.Count >= frame)
        {
            return null;
        }

        // OTP reverses the linear-scan stack register numbering when laying out the frame.
        for (int slot = 0; slot < slots.Length; slot++)
        {
            if (slots[slot] >= 0)
            {
                slots[slot] = last.Count - slots[slot] - 1;
            }
        }

        return (last.Count, slots, used);
    }

    private static int StackAllocationDestination(BeamInstruction instruction) => instruction.Definition.Opcode switch
    {
        FloatConvert or GetBinaryTail or GetBinaryPosition => 1,
        PutMapAssoc or PutMapExact => 2,
        StartBinaryMatch or StartBinaryMatchKnown => 3,
        CreateBinary or GetBinaryUtf8 or GetBinaryUtf16 or GetBinaryUtf32 => 4,
        GetBinaryInteger or GetBinaryFloat or GetBinarySegment => 6,
        MatchBinaryString or SkipBinaryBits or SkipBinaryUtf8 or SetBinaryPosition => -1,
        _ => StackWriteOperand(instruction)
    };

    private static int StackWriteOperand(BeamInstruction instruction) => instruction.Definition.Opcode switch
    {
        Move or GetHead or GetTail or MakeFun => 1,
        PutList or GetTupleElement => 2,
        PutTuple => 0,
        UpdateRecord => 3,
        BifZero or BifOne or BifTwo or BifThree or GcBifOne or GcBifTwo or GcBifThree => instruction.Operands.Count - 1,
        GetList => 1,
        BadMatch or BadRecord or CaseEnd or Swap or CallFunTyped => -1,
        _ => int.MinValue
    };

    private static int LinearFrameSizeOperand(byte opcode) => opcode switch
    {
        Allocate or AllocateHeap or Deallocate => 0,
        TailDynamicApply => 1,
        TailLocalCallWithFrame or TailExternalCallWithFrame => 2,
        _ => -1
    };
}
