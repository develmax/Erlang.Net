using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ReusePreCallConstructorInputs(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || !(code.Span.Contains(PutList) || code.Span.Contains(PutTuple))
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, stackOperands) = decoded;
        var edits = new Dictionary<int, (int End, BeamOperand Source)>();
        BeamProjectionFlow? flow = null;
        var forwarded = new HashSet<int>();
        for (int allocation = 0; allocation + 3 < body.Count; allocation++)
        {
            if (body[allocation] is not
                { Definition.Opcode: Allocate or AllocateHeap, Operands: [{ Value.Sign: > 0 }, ..] })
            {
                continue;
            }

            int call = allocation + 1;
            bool constructs = false;
            while (call < body.Count && body[call].Definition.Opcode is
                (Line or InitYRegisters or Move or GetTupleElement or GetList or GetHead or GetTail or TestHeap
                or BifZero or BifOne or BifTwo or BifThree or GcBifOne or GcBifTwo or GcBifThree or PutList or PutTuple))
            {
                constructs |= body[call].Definition.Opcode is PutList or PutTuple;
                call++;
            }

            if (!constructs || call >= body.Count || !IsFrameTrimCall(body[call].Definition.Opcode))
            {
                continue;
            }

            // There is no interior label that can bypass an initial save.
            // Use the full register transfer proof for BIFs and heap checks.
            for (int save = allocation + 1; save + 1 < call; save++)
            {
                if (body[save] is not
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.X, TypeIndex: null } source,
                        { Kind: BeamOperandParameters.Y, TypeIndex: null } slot]
                    } || (flow ??= new BeamProjectionFlow(body)).PlanEntryRegisterUses(
                        allocation,
                        save,
                        call,
                        source,
                        slot
                    ) is not { Uses: var uses })
                {
                    continue;
                }

                var constructors = uses.Where(pair => body[pair.Key].Definition.Opcode is PutList or PutTuple
                    && !body[pair.Key].Operands.Any(operand => operand.TypeIndex.HasValue
                        && SameProjectionRegister(operand, slot))).ToDictionary();
                int previous = edits.Count;
                RecordEntryArgumentUses(
                    body,
                    stackOperands,
                    constructors,
                    slot,
                    edits
                );
                if (edits.Count != previous)
                {
                    for (int info = allocation - 1; info >= 0; info--)
                    {
                        if (body[info].Definition.Opcode == FunctionInfo)
                        {
                            if (body[info + 1] is { Definition.Opcode: Label, Operands: [var entry] })
                            {
                                forwarded.Add((int)entry.Value);
                            }

                            break;
                        }
                    }
                }
            }

            allocation = call;
        }

        if (edits.Count == 0)
        {
            return null;
        }

        using var output = new MemoryStream(code.Length);
        int copied = 0;
        foreach (var (start, (end, source)) in edits.OrderBy(pair => pair.Key))
        {
            output.Write(code.Span[copied..start]);
            WriteRegister(output, source);
            copied = end;
        }

        output.Write(code.Span[copied..]);

        // Forwarding can retire the final use of the original spill.
        // Recompute ownership on the rewritten code before dropping any
        // roots, including the last slot of a non-tail calling frame.
        byte[] rewritten = output.ToArray();
        if (DecodeLateAtomicProjectionSlots(rewritten, labelCount) is not { } updated)
        {
            return rewritten;
        }

        var unused = ReadUnusedClosureFrameEntries(updated.Body, forwarded);

        return unused.Count == 0 ? rewritten : RewriteDisjointFrames(
            rewritten,
            updated.Body,
            updated.Item2,
            atomicOnly: false,
            entriesToCompact: unused
        ) ?? rewritten;
    }

    private static byte[]? EliminateEntryArgumentCopies(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<(int Start, int End, int Slot)> stackOperands,
        bool removeSpills,
        bool allowFramelessBranches = false
    )
    {
        using var output = new MemoryStream();
        BeamProjectionFlow? flow = null;
        int copied = 0;
        int functionStart = 0;
        for (int end = 0; end < body.Count; end++)
        {
            if (body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                continue;
            }

            int entry = functionStart;
            functionStart = end + 1;
            if (entry + 1 >= end || body[entry].Definition.Opcode != Label)
            {
                continue;
            }

            int allocation = entry + 1;
            while (allocation < end && (body[allocation].Definition.Opcode is Label or Line
                || IsEntryFramePredicate(body[allocation].Definition.Opcode)
                || IsUnframedEntryProjection(body[allocation])
                || body[allocation] is
                {
                    Definition.Opcode: BifZero,
                    Operands: [_, { Kind: BeamOperandParameters.X }]
                }))
            {
                allocation++;
            }

            if (allocation == end || body[allocation].Definition.Opcode is not (Allocate or AllocateHeap))
            {
                if (!allowFramelessBranches)
                {
                    continue;
                }

                allocation = FindLinearFrameSuffix(body, entry, end);
                if (PlanLinearStackSlots(
                    body,
                    allocation,
                    end,
                    includeUnchanged: true
                ) is null && !OwnsSingleBranchFrame(
                    body,
                    entry,
                    allocation,
                    end
                ))
                {
                    continue;
                }
            }
            else if (allowFramelessBranches)
            {
                continue;
            }

            int first = allocation + 1;
            int setupEnd = first;
            while (setupEnd < end && body[setupEnd].Definition.Opcode is InitYRegisters or Move or PutTuple or PutList or Line)
            {
                setupEnd++;
            }

            if (!removeSpills && !allowFramelessBranches
                && ReadDependentEntryCallCopies(
                    body,
                    allocation,
                    setupEnd,
                    end
                ) is { } pair)
            {
                output.Write(code.Span[copied..body[pair.FirstLoad].Offset]);
                output.WriteByte(Move);
                BeamCompactWriter.Write(output, XRegisterTag, 1);
                BeamCompactWriter.Write(output, XRegisterTag, 0);
                output.WriteByte(Move);
                WriteRegister(output, pair.SecondArgument);
                BeamCompactWriter.Write(output, XRegisterTag, 1);
                copied = body[pair.FirstLoad + 2].Offset;
                continue;
            }

            var remove = new Dictionary<int, BeamOperand>();
            var replace = new Dictionary<int, (int End, BeamOperand Source)>();
            var earlyLoads = new Dictionary<int, (int Use, BeamOperand Source)>();
            var oldLoads = new HashSet<int>();
            for (int save = first; save < setupEnd; save++)
            {
                if (body[save] is not { Definition.Opcode: Move, Operands: [var source, var slot] }
                    || source is not { Kind: BeamOperandParameters.X, TypeIndex: null }
                    || slot.Kind != BeamOperandParameters.Y)
                {
                    continue;
                }

                if ((flow ??= new BeamProjectionFlow(body)).PlanEntryRegisterUses(
                    entry,
                    save,
                    end,
                    source,
                    slot
                ) is { } plan && plan.RemoveSpill == removeSpills)
                {
                    // Retain branch-owned copies beyond the initial call setup.
                    // Their locations also constrain slot reuse on checked exits.
                    if (allowFramelessBranches && !removeSpills && plan.Uses.Keys.Any(use => use >= setupEnd))
                    {
                        continue;
                    }

                    foreach (var (use, (before, register, extended)) in plan.EarlyLoads)
                    {
                        if (extended)
                        {
                            // Revisit other spills after this move changes X availability.
                            remove.Clear();
                            replace.Clear();
                            earlyLoads.Clear();
                            oldLoads.Clear();
                            remove.Add(save, slot);
                            earlyLoads.Add(before, (use, register));
                            oldLoads.Add(use);
                            break;
                        }
                    }

                    if (remove.ContainsKey(save))
                    {
                        break;
                    }

                    if (plan.RemoveSpill)
                    {
                        remove.Add(save, slot);
                    }

                    RecordEntryArgumentUses(
                        body,
                        stackOperands,
                        plan.Uses,
                        slot,
                        replace
                    );
                    foreach (var (use, (before, register, _)) in plan.EarlyLoads)
                    {
                        earlyLoads.Add(before, (use, register));
                        oldLoads.Add(use);
                    }
                }
            }

            if (replace.Count == 0 && remove.Count == 0)
            {
                continue;
            }

            var replacements = replace.OrderBy(edit => edit.Key).ToArray();
            int replacement = 0;
            for (int index = first; index < end; index++)
            {
                BeamInstruction instruction = body[index];
                if (earlyLoads.TryGetValue(index, out var earlyLoad))
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    output.WriteByte(Move);
                    WriteRegister(output, earlyLoad.Source);
                    WriteRegister(output, body[earlyLoad.Use].Operands[1]);
                    copied = instruction.Offset;
                }

                if (oldLoads.Contains(index))
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    copied = body[index + 1].Offset;
                    continue;
                }

                if (remove.TryGetValue(index, out BeamOperand? slot))
                {
                    output.Write(code.Span[copied..instruction.Offset]);
                    output.WriteByte(InitYRegisters);
                    output.WriteByte(ExtendedListOperand);
                    BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
                    WriteRegister(output, slot);
                    copied = body[index + 1].Offset;
                    continue;
                }

                int next = body[index + 1].Offset;
                while (replacement < replacements.Length && replacements[replacement].Key < next)
                {
                    var (start, (finish, source)) = replacements[replacement++];
                    output.Write(code.Span[copied..start]);
                    WriteRegister(output, source);
                    copied = finish;
                }
            }
        }

        if (copied == 0)
        {
            return removeSpills && !allowFramelessBranches ? SinkEntryArgumentClobbers(code, body) : null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static (int FirstLoad, BeamOperand SecondArgument)? ReadDependentEntryCallCopies(
        IReadOnlyList<BeamInstruction> body,
        int allocation,
        int call,
        int end
    )
    {
        if (call >= end || body[allocation].Definition.Opcode != Allocate
            || body[call] is not
            {
                Definition.Opcode: LocalCall or ExternalCall,
                Operands: [{ Value: var arity }, _]
            } || arity != 2)
        {
            return null;
        }

        int last = call - 1;
        while (last > allocation && body[last].Definition.Opcode == Line)
        {
            last--;
        }

        if (last <= allocation + 1
            || body[last - 1] is not
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.Y, TypeIndex: null } second,
                { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsOne: true }
                ]
            }
            || body[last] is not { Definition.Opcode: Move, Operands: [var first, var target] }
            || first is not { Kind: BeamOperandParameters.Y, TypeIndex: null } || !IsBareX0(target))
        {
            return null;
        }

        BeamOperand? firstSource = null;
        BeamOperand? secondSource = null;
        BeamOperand live = body[allocation].Operands[1];
        for (int index = allocation + 1; index < last - 1; index++)
        {
            var instruction = body[index];
            if (instruction is
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } source,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } saved
                    ]
                } && source.Value < live.Value)
            {
                if (saved == first)
                {
                    firstSource = source;
                }

                if (saved == second)
                {
                    secondSource = source;
                }
            }
            else if (instruction.Definition.Opcode == InitYRegisters)
            {
                if (instruction.Operands.Contains(first))
                {
                    firstSource = null;
                }

                if (instruction.Operands.Contains(second))
                {
                    secondSource = null;
                }
            }
            else if (instruction.Definition.Opcode != Line)
            {
                return null;
            }
        }

        // The first argument reads the old X1 before the second replaces it.
        // Both stack definitions remain available to later continuations.
        return firstSource is { Value.IsOne: true } && secondSource is { Value: var original } && original >= 2
            ? (last - 1, secondSource)
            : null;
    }

    private static bool OwnsSingleBranchFrame(
        IReadOnlyList<BeamInstruction> body,
        int entry,
        int allocation,
        int end
    ) =>
        allocation >= 0
        && ReadDisjointFrameOwnership(body, entry, end) is { } ownership
        && ownership.Uses.Count == 1
        && ownership.Owners[allocation - entry] == UnframedOwner
        && Enumerable.Range(entry, allocation - entry).Any(index =>
            ownership.Owners[index - entry] == UnframedOwner
            && body[index].Definition.Opcode is Return or TailLocalCall or TailExternalCall);

    private static bool IsUnframedEntryProjection(BeamInstruction instruction) =>
        instruction.Definition.Opcode is GetTupleElement or GetList or GetHead or GetTail
        && instruction.Operands.All(operand => operand.Kind != BeamOperandParameters.Y);

    private static void RecordEntryArgumentUses(
        IReadOnlyList<BeamInstruction> body,
        IReadOnlyList<(int Start, int End, int Slot)> stackOperands,
        IReadOnlyDictionary<int, BeamOperand> uses,
        BeamOperand slot,
        Dictionary<int, (int End, BeamOperand Source)> edits
    )
    {
        foreach (var (use, source) in uses)
        {
            int first = body[use].Offset;
            int last = body[use + 1].Offset;
            int indexOfOperand = FirstStackOperandAtOrAfter(stackOperands, first);
            for (int index = indexOfOperand;
                index < stackOperands.Count && stackOperands[index].Start < last;
                index++)
            {
                var (start, finish, register) = stackOperands[index];
                if (register == slot.Value)
                {
                    edits.Add(start, (finish, source));
                }
            }
        }
    }
}
