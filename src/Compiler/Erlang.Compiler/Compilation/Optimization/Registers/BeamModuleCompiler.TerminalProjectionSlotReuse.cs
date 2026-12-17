using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // Recover the definitions behind the provisional Y operands. A slot number
    // alone is not a value identity. A new store can start an unrelated range.
    // At a join, incoming definitions of a live operand must agree on its home
    // because the machine code no longer has explicit phi instructions.
    private static (int Count, int[] Slots, (int Index, int OriginalRemoved, int Kept)? Trim)? AllocateFrameValues(
        IReadOnlyList<BeamInstruction> body,
        int entry,
        int allocation,
        int end,
        (BigInteger Reads, BigInteger Writes, bool FallsThrough, List<int>? Targets)[] effects,
        BigInteger[] live,
        BranchStackRewrites rewrites
    )
    {
        int start = allocation + 1;
        int width = (int)body[allocation].Operands[0].Value;
        if (!live[0].IsZero || effects.Length != end - start)
        {
            return null;
        }

        BigInteger defined = BigInteger.Zero;
        bool reused = false;
        for (int index = 0; index < effects.Length; index++)
        {
            byte opcode = body[start + index].Definition.Opcode;
            if (opcode is Swap or BinaryMatch or GetMapElements or CatchEnter or TryEnter
                or CatchEnd or TryEnd or TryCase or TryCaseEnd or LoopReceive or LoopReceiveEnd
                or Wait or WaitTimeout or ReceiveTimeout or RemoveMessage or ReceiveMarkerReserve
                or ReceiveMarkerUse or ReceiveMarkerClear or ReceiveMarkerBind or ExecutableLine or DebugLine)
            {
                return null;
            }

            if (opcode != InitYRegisters)
            {
                reused |= !(defined & effects[index].Writes).IsZero;
                defined |= effects[index].Writes;
            }
        }

        if (ReadDisjointFrameOwnership(body, entry, end) is not { } ownership
            || ownership.Uses.Count != 1 || !ownership.Uses.ContainsKey(allocation)
            || !CanRewriteInterCallFrame(
                body,
                entry,
                allocation,
                end,
                ownership.Owners
            ))
        {
            return null;
        }

        var incoming = new Dictionary<int, int>?[effects.Length];
        var parents = new List<int>();
        var sources = new List<(int Slot, int Definition)>();
        var operands = new Dictionary<int, int[]>();
        var points = new List<BeamFrameValueLiveness.Interval>();
        var clears = new Dictionary<int, int[]>();
        const int positionsPerInstruction = 2;
        int position = 0;
        for (int index = 0; index < effects.Length; index++)
        {
            int at = start + index;
            BeamInstruction instruction = body[at];
            byte opcode = instruction.Definition.Opcode;
            var (_, writes, fallsThrough, targets) = effects[index];
            var before = incoming[index];
            if (before is null && !live[index].IsZero)
            {
                return null;
            }

            // On a failing path none of the success definitions is available.
            // An unsupported multi-result operation is rejected above.
            if (targets is not null)
            {
                foreach (int target in targets)
                {
                    if (target <= index || !Propagate(target, before))
                    {
                        return null;
                    }
                }
            }

            int read = position++;
            int write = position++;
            // beam_ssa_pre_codegen:opt_get_list_is orders the Y projection
            // first. The other projection still reads the cons at that point.
            // The fused get_list no longer exposes that second use, so keep
            // the input live through the definitions in the Y scan.
            bool atomic = opcode is GetTupleElement or GetHead or GetTail
                or BifOne or BifTwo or BifThree or GcBifOne or GcBifTwo or GcBifThree;
            if (before is not null)
            {
                foreach (var (slot, value) in before)
                {
                    bool retained = fallsThrough && !((live[index + 1] & ~writes) & (BigInteger.One << slot)).IsZero;
                    points.Add(new(value, read, retained || !atomic ? position : write));
                }
            }

            Dictionary<int, int>? after = before;
            if (opcode == InitYRegisters)
            {
                if (!(writes & live[index + 1]).IsZero)
                {
                    return null;
                }

                clears.Add(at, before?.Values.ToArray() ?? []);
            }
            else
            {
                if (!writes.IsZero)
                {
                    after = before is null ? [] : new Dictionary<int, int>(before);
                }

                int destination = StackAllocationDestination(instruction);
                List<int>? sites = null;
                for (int operand = 0; operand < instruction.Operands.Count; operand++)
                {
                    if (instruction.Operands[operand] is not { Kind: BeamOperandParameters.Y } register)
                    {
                        continue;
                    }

                    int slot = (int)register.Value;
                    int value;
                    if (operand == destination || opcode == GetList && operand == 2)
                    {
                        value = parents.Count;
                        parents.Add(value);
                        sources.Add((slot, at));
                        after![slot] = value;
                        points.Add(new(value, write, position));
                    }
                    else if (before is null || !before.TryGetValue(slot, out value))
                    {
                        return null;
                    }

                    (sites ??= []).Add(value);
                }

                if (sites is not null)
                {
                    operands.Add(at, sites.ToArray());
                }
            }

            if (fallsThrough && index + 1 < effects.Length && !Propagate(index + 1, after))
            {
                return null;
            }
        }

        // beam_ssa_pre_codegen:live_intervals keeps holes across disjoint arms.
        // Join adjacent ranges only, then let the common scan turn the Y pool.
        var intervals = new List<BeamFrameValueLiveness.Interval>();
        var last = new Dictionary<int, int>();
        foreach (var interval in points)
        {
            int value = Root(interval.Value);
            if (last.TryGetValue(value, out int previous) && intervals[previous].End == interval.Begin)
            {
                intervals[previous] = intervals[previous] with { End = interval.End };
            }
            else
            {
                last[value] = intervals.Count;
                intervals.Add(interval with { Value = value });
            }
        }

        // X arguments already exist at entry, before the saves are emitted
        // in parallel-move order. Reserve them by source register number.
        var arguments = new Dictionary<int, int>();
        for (int at = start; at < end; at++)
        {
            if (body[at].Definition.Opcode is Line or InitYRegisters)
            {
                continue;
            }

            if (body[at] is not
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X } argument, { Kind: BeamOperandParameters.Y }]
                } || argument.Value >= body[allocation].Operands[^1].Value)
            {
                break;
            }

            arguments.TryAdd(Root(operands[at][0]), (int)argument.Value);
        }

        // reserve_xregs can prefer the final argument register when its
        // previous value is dead on every edge. Keep an actual stack home
        // for any range crossing a clobber or lacking a single definition.
        var promoted = new Dictionary<int, (int Register, int? Move)>();
        var reserved = new Dictionary<int, int>();
        var joins = Enumerable.Range(0, parents.Count).GroupBy(Root)
            .Where(group => group.Skip(1).Any()).Select(group => group.Key).ToHashSet();
        foreach (var (at, values) in operands)
        {
            if (body[at] is not
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.Y, TypeIndex: null },
                    { Kind: BeamOperandParameters.X, TypeIndex: null } target]
                })
            {
                continue;
            }

            int value = Root(values[0]);
            int first = sources[value].Definition;
            int register = (int)target.Value;
            if (joins.Contains(value) || intervals[last[value]].End > (at - start + 1) * positionsPerInstruction
                || body[first].Definition.Opcode is not (GetTupleElement or GetHead or GetTail or GetList)
                || body[first].Definition.Opcode == GetList && body[first].Operands.Skip(1)
                    .Any(destination => SameProjectionRegister(destination, target))
                || reserved.TryGetValue(register, out int occupied) && occupied >= first)
            {
                continue;
            }

            bool stable = true;
            for (int step = first + 1; step < at; step++)
            {
                byte opcode = body[step].Definition.Opcode;
                // opt_move_to_x0 has already placed an independent reload
                // after the kills. Folding it into an earlier projection
                // would undo the final move/call scheduling decision.
                if (opcode is Label or Jump or TestHeap or SelectValue or SelectTupleArity
                    || register == 0 && opcode == InitYRegisters
                    || !PreservesFrameCopyRegister(body[step], target))
                {
                    stable = false;
                    break;
                }
            }

            if (stable && rewrites.Flow is { } flow && flow.Value.IsBranchTemporaryDead(first, target))
            {
                promoted.Add(value, (register, at));
                reserved[register] = at;
            }
        }

        // find_yregs_is / prefer_xregs. A saved result needs a home only
        // when a live edge crosses a clobber. In this lowered representation
        // a write to the physical result register is also a clobber.
        bool promotedField = false;
        if (rewrites.Flow is { } graph)
        {
            var resultRegister = new BeamOperand(BeamOperandParameters.X, 0);
            var occupied = promoted.Where(pair => pair.Value.Register == 0)
                .Select(pair => (First: sources[pair.Key].Definition, Last: pair.Value.Move!.Value))
                .ToArray();
            var liveSites = new Dictionary<int, List<int>>();
            for (int index = 0; index < incoming.Length; index++)
            {
                if (incoming[index] is not { } state)
                {
                    continue;
                }

                foreach (int id in state.Values)
                {
                    if (!liveSites.TryGetValue(id, out var sites))
                    {
                        sites = [];
                        liveSites.Add(id, sites);
                    }

                    sites.Add(start + index);
                }
            }

            var retained = new HashSet<int>();
            int busyUntil = start - 1;
            for (int value = 0; value < sources.Count; value++)
            {
                int first = sources[value].Definition;
                if (first < busyUntil || retained.Contains(first) || Root(value) != value || joins.Contains(value)
                    || arguments.ContainsKey(value) || promoted.ContainsKey(value))
                {
                    continue;
                }

                var definition = body[first];
                bool save = definition is
                {
                    Definition.Opcode: Move,
                    Operands: [{ Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null }, _]
                };
                if (!save && !IsConstructor(definition.Definition.Opcode))
                {
                    continue;
                }

                int final = start + (intervals[last[value]].End - 1) / positionsPerInstruction;
                if (save)
                {
                    // A failure arm can restore a call result long after the
                    // successful path has consumed it. Prove availability only
                    // on live edges, before overwriting X0 on the other arm.
                    if (!liveSites.TryGetValue(value, out var sites))
                    {
                        if (first > start && IsResultCall(body[first - 1].Definition.Opcode))
                        {
                            promoted.Add(value, (0, first));
                        }

                        continue;
                    }

                    if (occupied.Any(range => range.First <= final && first <= range.Last))
                    {
                        continue;
                    }

                    int slot = sources[value].Slot;
                    var through = new List<int>();
                    var roots = new List<int>();
                    var restores = new List<int>();
                    bool consumed = false;
                    bool preserved = true;
                    foreach (int at in sites)
                    {
                        var step = body[at];
                        // The live prefix of a collecting BIF is fixed. Do
                        // not move an operand outside its declared roots.
                        if (step.Definition.Opcode is GcBifOne or GcBifTwo or GcBifThree
                            && step.Operands[1].Value.IsZero)
                        {
                            preserved = false;
                            break;
                        }

                        if (step is
                            {
                                Definition.Opcode: Move,
                                Operands: [{ Kind: BeamOperandParameters.Y } source,
                                { Kind: BeamOperandParameters.X, Value.IsZero: true }]
                            } && source.Value == slot)
                        {
                            restores.Add(at);
                            continue;
                        }

                        if (operands.TryGetValue(at, out var inputs) && inputs.Contains(value))
                        {
                            // Phi copies constrain both the incoming value and
                            // the home shared by the predecessor definitions.
                            // Keep that reservation until the join is assigned.
                            if (step.Definition.Opcode == Move && inputs.Length == 2
                                && joins.Contains(Root(inputs[1])))
                            {
                                preserved = false;
                                break;
                            }

                            consumed = true;
                        }

                        if (effects[at - start].FallsThrough && at + 1 < end
                            && incoming[at - start + 1]?.GetValueOrDefault(slot, -1) == value)
                        {
                            through.Add(at);
                            if (step.Definition.Opcode == TestHeap && step.Operands[^1].Value.IsZero)
                            {
                                roots.Add(at);
                            }
                            else if (!PreservesFrameCopyRegister(step, resultRegister))
                            {
                                preserved = false;
                                break;
                            }
                        }
                    }

                    if (preserved && consumed)
                    {
                        promoted.Add(value, (0, first));
                        rewrites.Removed.UnionWith(restores);
                        rewrites.ExtraHeapRoots.UnionWith(roots);
                        retained.UnionWith(through);
                    }

                    continue;
                }

                if (final <= first || !operands.TryGetValue(final, out var uses) || !uses.Contains(value)
                    || !IsConstructor(body[final].Definition.Opcode)
                    || occupied.Any(range => range.First <= final && first <= range.Last)
                    || !graph.Value.IsBranchTemporaryDead(first, resultRegister))
                {
                    continue;
                }

                bool safe = true;
                List<int>? heaps = null;
                for (int at = first + 1; at < final; at++)
                {
                    var step = body[at];
                    if (step.Definition.Opcode == TestHeap && step.Operands[^1].Value.IsZero)
                    {
                        (heaps ??= []).Add(at);
                        continue;
                    }

                    if (step.Definition.Opcode is Label or Jump or SelectValue or SelectTupleArity
                        || effects[at - start].Targets is { Count: > 0 }
                        || !PreservesFrameCopyRegister(step, resultRegister))
                    {
                        safe = false;
                        break;
                    }
                }

                if (safe)
                {
                    promoted.Add(value, (0, null));
                    busyUntil = final;
                    if (heaps is not null)
                    {
                        rewrites.ExtraHeapRoots.UnionWith(heaps);
                    }
                }
            }

            // Allocate short-lived projections from the remaining X pool.
            // The original X0 may still be required on a badmatch edge.
            // Use half-open lifetimes so a destructive list read can leave
            // the tail in the register that held the cons cell.
            var claims = promoted.Where(pair => pair.Value.Register != 0)
                .Select(pair => (Register: pair.Value.Register, First: sources[pair.Key].Definition,
                    Last: pair.Value.Move!.Value)).ToList();
            int limit = body.Skip(start).Take(end - start).SelectMany(step => step.Operands)
                .Where(operand => operand.Kind == BeamOperandParameters.X)
                .Select(operand => (int)operand.Value)
                .DefaultIfEmpty().Max();
            for (int value = 0; value < sources.Count; value++)
            {
                int first = sources[value].Definition;
                var definition = body[first];
                if (!IsProjection(definition.Definition.Opcode) || promoted.ContainsKey(value)
                    || Root(value) != value || joins.Contains(value)
                    || !liveSites.TryGetValue(value, out var sites))
                {
                    continue;
                }

                int final = sites[^1];
                if (!operands.TryGetValue(final, out var uses) || !uses.Contains(value)
                    || !IsProjection(body[final].Definition.Opcode) && !IsEntryFramePredicate(body[final].Definition.Opcode)
                    || sites.Any(at => body[at].Definition.Opcode is Label or Jump or TestHeap
                        || !IsProjection(body[at].Definition.Opcode) && !IsEntryFramePredicate(body[at].Definition.Opcode)
                            && body[at].Definition.Opcode is not (Line or Move or InitYRegisters)))
                {
                    continue;
                }

                for (int register = 1; register <= limit; register++)
                {
                    var target = new BeamOperand(BeamOperandParameters.X, register);
                    if (claims.Any(range => range.Register == register && range.First < final && first < range.Last)
                        || definition.Definition.Opcode == GetList && definition.Operands.Skip(1)
                            .Any(operand => SameProjectionRegister(target, operand))
                        || sites.Any(at => at != final && !PreservesFrameCopyRegister(body[at], target))
                        || !graph.Value.IsBranchTemporaryDead(first, target))
                    {
                        continue;
                    }

                    promoted.Add(value, (register, null));
                    claims.Add((register, first, final));
                    promotedField = true;
                    break;
                }
            }
        }

        static bool IsProjection(byte opcode) => opcode is GetTupleElement or GetList or GetHead or GetTail;

        static bool IsConstructor(byte opcode) => opcode is MakeFun or PutList or PutTuple;

        var ordered = last.Keys.Where(value => !promoted.ContainsKey(value))
            .OrderBy(value => arguments.GetValueOrDefault(value, int.MaxValue))
            .ThenBy(value => value)
            .Select((value, order) => (value, order))
            .ToDictionary(item => item.value, item => item.order);
        var ranges = intervals.Where(interval => ordered.ContainsKey(interval.Value))
            .Select(interval => interval with
            {
                Value = ordered[interval.Value],
                Begin = arguments.ContainsKey(interval.Value) && interval.Begin == (sources[interval.Value].Definition - start) * positionsPerInstruction + 1
                    ? 0 : interval.Begin
            });
        var (count, homes) = BeamFrameValueLiveness.AllocateBranchedYSlots(ranges);
        // A non-tail call still needs the continuation even when no
        // values survive it. Retain allocate/deallocate with width zero.
        if (!reused && promoted.Count == 0 || count == 0 && ordered.Count != 0
            || count > width || count == width && !promotedField)
        {
            return null;
        }

        foreach (var (at, values) in operands)
        {
            int[] assigned = new int[values.Length];
            for (int ordinal = 0; ordinal < values.Length; ordinal++)
            {
                int value = Root(values[ordinal]);
                if (promoted.TryGetValue(value, out var location))
                {
                    rewrites.XOperands.Add((at, ordinal), location.Register);
                    if (location.Move is int removed)
                    {
                        rewrites.Removed.Add(removed);
                    }
                }
                else
                {
                    assigned[ordinal] = Home(value);
                }
            }

            rewrites.ValueSites.Add(at, assigned);
        }

        // Initialize only homes not written unconditionally before the first
        // possible GC. Later clears must never clear a live alias at a join.
        var initial = new SortedSet<int>(Enumerable.Range(0, count));
        for (int at = start; at < end; at++)
        {
            BeamInstruction instruction = body[at];
            if (instruction.Definition.Opcode is Line or InitYRegisters)
            {
                continue;
            }

            if (instruction.Definition.Opcode is not (Move or GetTupleElement or GetList or GetHead or GetTail))
            {
                break;
            }

            if (operands.TryGetValue(at, out var values))
            {
                int destination = StackAllocationDestination(instruction);
                int ordinal = 0;
                for (int operand = 0; operand < instruction.Operands.Count; operand++)
                {
                    if (instruction.Operands[operand].Kind == BeamOperandParameters.Y)
                    {
                        if (operand == destination || instruction.Definition.Opcode == GetList && operand == 2)
                        {
                            if (!promoted.ContainsKey(Root(values[ordinal])))
                            {
                                initial.Remove(Home(values[ordinal]));
                            }
                        }

                        ordinal++;
                    }
                }
            }
        }

        rewrites.ValueSites.Add(allocation, initial.ToArray());
        var bySlot = Enumerable.Range(0, parents.Count)
            .Where(value => !promoted.ContainsKey(Root(value))).ToLookup(value => sources[value].Slot);
        foreach (var (at, protectedValues) in clears)
        {
            int[] cleared = at == start ? [] : body[at].Operands.Skip(1)
                .SelectMany(slot => bySlot[(int)slot.Value])
                .Where(value => sources[value].Definition < at)
                .Select(Home)
                .Except(protectedValues.Where(value => !promoted.ContainsKey(Root(value))).Select(Home))
                .Order().ToArray();
            rewrites.ValueSites.Add(at, cleared);
        }

        // beam_ssa_codegen:def_is and def_successors. Track definitely
        // initialized values separately from the GC-safe nils at allocation.
        // A failing instruction transfers the state before its destinations.
        var definitions = new HashSet<int>?[effects.Length];
        definitions[0] = [];
        for (int index = 0; index < effects.Length; index++)
        {
            if (definitions[index] is not { } current)
            {
                continue;
            }

            int at = start + index;
            var instruction = body[at];
            var (_, writes, fallsThrough, targets) = effects[index];
            if (targets is not null)
            {
                foreach (int target in targets)
                {
                    MergeDefined(target, current);
                }
            }

            if (instruction.Definition.Opcode == InitYRegisters)
            {
                current.ExceptWith(rewrites.ValueSites[at]);
            }
            else if (IsResultCall(instruction.Definition.Opcode))
            {
                // Protect the physical home even if a different value used it
                // on another path. Call arguments have already been moved to X.
                var retained = incoming[index]?.Values.Where(value => !promoted.ContainsKey(Root(value)))
                    .Select(Home).ToHashSet() ?? [];
                int[] killed = current.Except(retained).Order().ToArray();
                if (killed.Length > 0)
                {
                    int insert = at;
                    while (insert > start && body[insert - 1].Definition.Opcode == Line)
                    {
                        insert--;
                    }

                    // opt_move_to_x0 keeps the last independent X0 move by the call.
                    if (insert > start && body[insert - 1] is
                        {
                            Definition.Opcode: Move,
                            Operands: [var source, { Kind: BeamOperandParameters.X, Value.IsZero: true }]
                        } && (source.Kind != BeamOperandParameters.Y
                            || !killed.Contains(rewrites.ValueSites[insert - 1][0])))
                    {
                        insert--;
                    }

                    rewrites.CallKills.Add(insert, killed);
                    current.ExceptWith(killed);
                }
            }
            else if (!writes.IsZero && operands.TryGetValue(at, out var values))
            {
                foreach (int value in values)
                {
                    if (sources[value].Definition == at && !promoted.ContainsKey(Root(value)))
                    {
                        current.Add(Home(value));
                    }
                }
            }

            if (fallsThrough && index + 1 < effects.Length)
            {
                MergeDefined(index + 1, current);
            }
        }

        return (count, [], null);

        void MergeDefined(int target, HashSet<int> state)
        {
            if (definitions[target] is { } previous)
            {
                previous.IntersectWith(state);
            }
            else
            {
                definitions[target] = new HashSet<int>(state);
            }
        }

        int Home(int value) => homes[ordered[Root(value)]];

        int Root(int value)
        {
            while (parents[value] != value)
            {
                parents[value] = parents[parents[value]];
                value = parents[value];
            }

            return value;
        }

        bool Propagate(int target, Dictionary<int, int>? state)
        {
            BigInteger needed = live[target];
            if (needed.IsZero)
            {
                return true;
            }

            if (state is null)
            {
                return false;
            }

            var merged = incoming[target] ??= [];
            foreach (var (slot, value) in state)
            {
                BigInteger bit = BigInteger.One << slot;
                if ((needed & bit).IsZero)
                {
                    continue;
                }

                needed &= ~bit;
                if (merged.TryGetValue(slot, out int other))
                {
                    int left = Root(other);
                    int right = Root(value);
                    parents[Math.Max(left, right)] = Math.Min(left, right);
                }
                else
                {
                    merged.Add(slot, value);
                }
            }

            return needed.IsZero;
        }
    }
}
