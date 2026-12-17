using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? SchedulePostCallClosureArguments(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(MakeFun)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        var entries = new HashSet<int>();
        BeamProjectionFlow? flow = null;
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
            if (entry >= end || body[entry] is not { Definition.Opcode: Label, Operands: [var label] }
                || !HasUnprotectedCallKillSchedule(body, entry))
            {
                continue;
            }

            for (int heap = entry + 2; heap + 3 < end; heap++)
            {
                if (body[heap] is not { Definition.Opcode: TestHeap, Operands: [_, { Value.IsZero: true }] }
                    || body[heap + 1] is not
                    {
                        Definition.Opcode: MakeFun,
                        Operands: [var lambda, { Kind: BeamOperandParameters.Y, TypeIndex: null } closure, { Value.IsZero: true }]
                    })
                {
                    continue;
                }

                int first = heap;
                while (first > entry && body[first - 1].Definition.Opcode == Move)
                {
                    first--;
                }

                if (first == heap || first <= entry || body[first - 1].Definition.Opcode is not (LocalCall or ExternalCall))
                {
                    continue;
                }

                int after = heap + 2;
                while (after < end && body[after].Definition.Opcode == Move)
                {
                    after++;
                }

                int call = after;
                while (call < end && body[call].Definition.Opcode == Line)
                {
                    call++;
                }

                if (call >= end || body[call].Definition.Opcode is not
                    (LocalCall or ExternalCall or TailLocalCallWithFrame or TailExternalCallWithFrame)
                    || !TryScheduleClosureArguments(
                        body,
                        first,
                        heap,
                        after,
                        call,
                        entry,
                        end,
                        closure,
                        flow ??= new BeamProjectionFlow(body),
                        out var copies
                    ))
                {
                    continue;
                }

                // The previous call established an initialized frame. Keep its
                // result as the sole X root until the empty closure is built.
                int prior = first - 2;
                while (prior > entry && body[prior].Definition.Opcode == Line)
                {
                    prior--;
                }

                // An earlier result saved just before this call may be
                // overwritten by its successor before any path reads it.
                if (prior > entry && body[prior].Offset >= copied
                    && body[prior - 1].Definition.Opcode is LocalCall or ExternalCall
                    && body[prior] is
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.X, Value.IsZero: true },
                        { Kind: BeamOperandParameters.Y, TypeIndex: null } slot]
                    }
                    && flow.IsDeferredSlotDeadAfterUse(
                        prior,
                        entry,
                        end,
                        slot
                    ))
                {
                    output.Write(code.Span[copied..body[prior].Offset]);
                    copied = body[prior + 1].Offset;
                }

                output.Write(code.Span[copied..body[first].Offset]);
                WriteHeapRoots(
                    output,
                    code,
                    body[heap].Offset,
                    body[heap + 1].Offset,
                    0,
                    1
                );
                output.WriteByte(MakeFun);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, lambda.Value);
                BeamCompactWriter.Write(output, XRegisterTag, 1);
                output.WriteByte(ExtendedListOperand);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 0);
                output.Write(copies);
                copied = body[after].Offset;
                entries.Add((int)label.Value);
                heap = call;
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);
        byte[] scheduled = output.ToArray();
        if (DecodeLateAtomicProjectionSlots(scheduled, labelCount) is not { } decoded)
        {
            return null;
        }

        return RewriteDisjointFrames(
            scheduled,
            decoded.Body,
            decoded.StackOperands,
            atomicOnly: false,
            entriesToCompact: entries
        ) ?? scheduled;
    }

    private static bool TryScheduleClosureArguments(
        IReadOnlyList<BeamInstruction> body,
        int first,
        int heap,
        int after,
        int call,
        int entry,
        int end,
        BeamOperand closure,
        BeamProjectionFlow flow,
        out byte[] copies
    )
    {
        copies = [];
        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        var x1 = new BeamOperand(BeamOperandParameters.X, 1);
        var values = new Dictionary<BeamOperand, BeamOperand> { [x0] = x0 };
        if (!Propagate(first, heap))
        {
            return false;
        }

        // test_heap with Live=0 kills every incoming X value. Only copies
        // saved in the frame may be used by the original argument setup.
        foreach (var register in values.Keys.Where(key => key.Kind == BeamOperandParameters.X).ToArray())
        {
            values.Remove(register);
        }

        values[closure] = x1;
        if (!Propagate(heap + 2, after) || !values.TryGetValue(x0, out var function) || function != x1)
        {
            return false;
        }

        int arity = (int)body[call].Operands[0].Value;
        if (arity < 2 || arity > values.Count)
        {
            return false;
        }

        using var moves = new MemoryStream();
        foreach (var (target, value) in values)
        {
            if (target.Kind != BeamOperandParameters.Y || flow.IsDeferredSlotDeadAfterUse(
                call,
                entry,
                end,
                target
            ))
            {
                continue;
            }

            if (value != x0)
            {
                return false;
            }

            WriteCopy(x0, target);
        }

        // Walk the outgoing dependency chain before replacing X0 or X1.
        // A two-register cycle becomes swap as in beam_ssa_codegen.
        bool usesResult = false;
        for (int index = arity - 1; index > 0; index--)
        {
            var target = new BeamOperand(BeamOperandParameters.X, index);
            if (!values.TryGetValue(target, out var value))
            {
                return false;
            }

            if (value == x0)
            {
                usesResult = true;
            }

            if (index == 1)
            {
                if (!usesResult)
                {
                    return false;
                }

                if (value == x0)
                {
                    WriteCallArgumentCycle(moves, [0, 1]);
                    break;
                }

                WriteCopy(x1, x0);
                if (value == x1)
                {
                    break;
                }
            }

            WriteCopy(value, target);
        }

        copies = moves.ToArray();

        return true;

        bool Propagate(int begin, int limit)
        {
            for (int index = begin; index < limit; index++)
            {
                if (body[index].Operands is not [{ TypeIndex: null } source,
                    { Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null } target])
                {
                    return false;
                }

                if (IsNonRegisterValue(source))
                {
                    values[target] = source;
                }
                else if (values.TryGetValue(source, out var value))
                {
                    values[target] = value;
                }
                else
                {
                    return false;
                }
            }

            return true;
        }

        void WriteCopy(BeamOperand source, BeamOperand target)
        {
            moves.WriteByte(Move);
            WriteTupleJoinOperand(moves, source);
            WriteRegister(moves, target);
        }
    }

    private byte[]? ForwardOutgoingClosureRegisters(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(MakeFun)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        HashSet<int>? untyped = null;
        HashSet<int>? tuples = null;
        for (int make = 0; make + 2 < body.Count; make++)
        {
            if (body[make] is not
                {
                    Definition.Opcode: MakeFun,
                    Operands: [var lambda, { Kind: BeamOperandParameters.X, TypeIndex: null } temporary, _, ..]
                })
            {
                continue;
            }

            bool exchange = body[make + 1].Definition.Opcode == Swap;
            BeamOperand target;
            int copy;
            // Preserve a typed closure's exchange. An early argument move
            // may have bypassed the annotation barrier. Rebuild the cycle
            // only for an empty environment and a fresh register immediately
            // above the live prefix, so no capture or GC root is displaced.
            if (!exchange && make >= 2 && body[make - 1].Offset >= copied
                && body[make].Operands.Count == 3 && body[make].Operands[2].Value.IsZero
                && body[make - 2] is { Definition.Opcode: TestHeap, Operands: [_, var live] }
                && body[make - 1] is
                {
                    Definition.Opcode: Move,
                    Operands: [var input, { Kind: BeamOperandParameters.X, TypeIndex: null } scratch]
                }
                && input == temporary && scratch.Value == live.Value && input.Value < live.Value
                && lambda.Value.Sign >= 0 && lambda.Value < closures.Count
                && (tuples ??= FindTupleClosureReturns(body))
                    .Contains(MapClosureEntryLabel(closures[(int)lambda.Value].Entry)))
            {
                output.Write(code.Span[copied..body[make - 1].Offset]);
                WriteClosureDestination(make, scratch);
                output.WriteByte(Swap);
                WriteRegister(output, temporary);
                WriteRegister(output, scratch);
                copied = body[make + 1].Offset;

                continue;
            }

            if (exchange)
            {
                // beam_block:swap_opt_block can fold the swap only within
                // one block. A result_type annotation splits the block after
                // make_fun3. Require a return path with unrestricted result.
                var pair = body[make + 1].Operands;
                if (pair.Count != 2 || !pair.Contains(temporary)
                    || closures.Count == 0 || lambda.Value.Sign < 0 || lambda.Value >= closures.Count
                    || closures[(int)lambda.Value].Arity <= closures[(int)lambda.Value].CaptureCount
                    || body[make].Operands.Skip(3).Any(value => SameProjectionRegister(value, temporary))
                    || !(untyped ??= FindUnrestrictedClosureReturns(body))
                        .Contains(MapClosureEntryLabel(closures[(int)lambda.Value].Entry)))
                {
                    continue;
                }

                target = pair[0] == temporary ? pair[1] : pair[0];
                if (target is not { Kind: BeamOperandParameters.X, TypeIndex: null } || target == temporary)
                {
                    continue;
                }

                copy = make + 1;
            }
            else if (ReadOutgoingClosureCopy(body, make, temporary) is { } reload)
            {
                copy = reload;
                target = body[copy].Operands[1];
            }
            else
            {
                continue;
            }

            // make_fun3 reads the complete capture vector before writing its
            // destination. The call's register can therefore also be a capture.
            output.Write(code.Span[copied..body[make].Offset]);
            if (exchange)
            {
                output.WriteByte(Move);
                WriteRegister(output, target);
                WriteRegister(output, temporary);
            }

            WriteClosureDestination(make, target);
            output.Write(code.Span[body[make + 1].Offset..body[copy].Offset]);
            copied = body[copy + 1].Offset;
            make = copy;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        void WriteClosureDestination(int index, BeamOperand target)
        {
            int firstOperand = body[index].Offset + 1;
            var cursor = new BeamCursor(code[firstOperand..]);
            _ = BeamCompactReader.Read(cursor);
            int destination = firstOperand + cursor.Position;
            _ = BeamCompactReader.Read(cursor);
            output.Write(code.Span[body[index].Offset..destination]);
            WriteRegister(output, target);
            output.Write(code.Span[(firstOperand + cursor.Position)..body[index + 1].Offset]);
        }
    }

    private static HashSet<int> FindTupleClosureReturns(IReadOnlyList<BeamInstruction> body)
    {
        var entries = new HashSet<int>();
        int entry = -1;
        for (int index = 1; index < body.Count; index++)
        {
            if (body[index - 1].Definition.Opcode == FunctionInfo)
            {
                entry = body[index] is { Definition.Opcode: Label, Operands: [var label] } ? (int)label.Value : -1;
                continue;
            }

            if (entry < 0)
            {
                continue;
            }

            // A single straight-line constructor reached through argument
            // tests. Reject branches, calls, alternative entries and handlers.
            if (body[index].Definition.Opcode == Return
                && body[index - 1] is
                {
                    Definition.Opcode: PutTuple,
                    Operands: [{ Kind: BeamOperandParameters.X, Value.IsZero: true }, ..]
                })
            {
                entries.Add(entry);
            }

            if (body[index].Definition.Opcode is not
                (IsTuple or TestArity or IsTaggedTuple or GetTupleElement or TestHeap or PutTuple or Move or Line))
            {
                entry = -1;
            }
        }

        return entries;
    }

    // beam_call_types:types/3 defaults to any outside the specialized modules.
    private static bool HasOpaqueExternalResult(string module)
    {
        const string mathModule = "math";

        return module is not (ErlangModuleNames.Module or ListModuleNames.Module or MapModuleNames.Module or mathModule);
    }

    // beam_call_types:types/3 models only these lists functions.
    // All other exports fall through to the unconstrained result.
    private static bool HasListCallType(string name, int arity) => arity switch
    {
        1 => name is ListModuleNames.Append or ListModuleNames.DropLast or ListModuleNames.Flatten
            or ListModuleNames.Reverse or ListModuleNames.Sort or ListModuleNames.UniqueSort or ListModuleNames.Unzip,
        2 => name is ListModuleNames.Append or ListModuleNames.Subtract or ListModuleNames.All or ListModuleNames.Any
            or ListModuleNames.Member or ListModuleNames.Prefix or ListModuleNames.Suffix or ListModuleNames.DropWhile
            or ListModuleNames.Duplicate or ListModuleNames.Filter or ListModuleNames.Map or ListModuleNames.TakeWhile
            or ListModuleNames.Zip or ListModuleNames.Partition or ListModuleNames.Search or ListModuleNames.SplitWith,
        3 => name is ListModuleNames.KeyMember or ListModuleNames.KeyFind or ListModuleNames.FoldLeft
            or ListModuleNames.FoldRight or ListModuleNames.ZipWith or ListModuleNames.MapFoldLeft or ListModuleNames.MapFoldRight,
        _ => false
    };

    private HashSet<int> FindUnrestrictedClosureReturns(IReadOnlyList<BeamInstruction> body)
    {
        var atomNames = atoms.OrderBy(pair => pair.Value).Select(pair => pair.Key).ToArray();
        var opaqueImports = imports.Where(pair => HasOpaqueExternalResult(atomNames[pair.Key.Module - 1])
                || atomNames[pair.Key.Module - 1] == ListModuleNames.Module
                && !HasListCallType(atomNames[pair.Key.Function - 1], pair.Key.Arity))
            .Select(pair => pair.Value).ToHashSet();
        var explicitArities = closures.GroupBy(item => MapClosureEntryLabel(item.Entry))
            .ToDictionary(group => group.Key, group => group.Min(item => item.Arity - item.CaptureCount));
        var callers = new Dictionary<int, HashSet<int>>();
        var opaqueResults = new HashSet<int>();
        var entries = new HashSet<int>();
        int entry = -1;
        int start = 0;
        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        for (int index = 1; index < body.Count; index++)
        {
            if (body[index - 1].Definition.Opcode == FunctionInfo)
            {
                start = index + 1;
                entry = body[index] is { Definition.Opcode: Label, Operands: [var label] } ? (int)label.Value : -1;
            }

            if (entry < 0)
            {
                continue;
            }

            // A tail call forwards the callee's result without refining it.
            // Track only argument-independent evidence through the call graph.
            // A projection may be specialized at another call site.
            var instruction = body[index];
            if (instruction.Definition.Opcode is TailLocalCall or TailLocalCallWithFrame)
            {
                int callee = (int)instruction.Operands[1].Value;
                if (!callers.TryGetValue(callee, out var parents))
                {
                    parents = [];
                    callers.Add(callee, parents);
                }

                parents.Add(entry);
                continue;
            }

            if (instruction.Definition.Opcode is TailExternalCall or TailExternalCallWithFrame
                && opaqueImports.Contains((int)instruction.Operands[1].Value))
            {
                opaqueResults.Add(entry);
                continue;
            }

            if (instruction.Definition.Opcode != Return)
            {
                continue;
            }

            int producer = index - 1;
            while (producer > 0 && body[producer].Definition.Opcode == Label)
            {
                producer--;
            }

            if (body[producer].Definition.Opcode == Deallocate && producer > 0)
            {
                producer--;
            }

            if (explicitArities.TryGetValue(entry, out int arity)
                && HasUnrestrictedBranchReturn(
                    body,
                    start,
                    index,
                    arity,
                    opaqueImports
                ))
            {
                // A callback argument starts as any. Keep this proof local:
                // a direct caller of the same function can specialize it.
                entries.Add(entry);
            }

            // Ending a successful try does not change the call result in X0.
            if (producer > start && body[producer].Definition.Opcode == TryEnd
                && body[producer - 1] is { Definition.Opcode: ExternalCall, Operands: [_, var imported] }
                && opaqueImports.Contains((int)imported.Value))
            {
                opaqueResults.Add(entry);
            }

            // An exception handler may return a thrown term of any type.
            // Projecting an unconstrained argument field also permits any term.
            if (body[producer].Definition.Opcode == CatchEnd
                || body[producer] is { Definition.Opcode: GetTupleElement, Operands: [var input, var field, var result] }
                && input == x0 && result == x0
                && (producer == start + 1 && field.Value.Sign > 0
                    && body[start] is { Definition.Opcode: IsTaggedTuple, Operands: [_, var tagged, _, _] } && tagged == x0
                    || producer == start + 3
                    && body[start] is { Definition.Opcode: IsTuple, Operands: [_, var tuple] } && tuple == x0
                    && body[start + 1] is { Definition.Opcode: SelectTupleArity, Operands: [var selected, ..] }
                    && SameProjectionRegister(selected, x0) && body[start + 2].Definition.Opcode == Label
                    || producer == start + 2
                    && body[start] is { Definition.Opcode: IsTuple, Operands: [_, var plain] } && plain == x0
                    && body[start + 1] is { Definition.Opcode: TestArity, Operands: [_, var tested, _] } && tested == x0))
            {
                entries.Add(entry);
            }
        }

        // Joining any with another return type yields any. Visit recursive
        // components only when a path to an opaque call has been established.
        var pending = new Queue<int>(opaqueResults);
        while (pending.TryDequeue(out int callee))
        {
            if (!callers.TryGetValue(callee, out var parents))
            {
                continue;
            }

            foreach (int parent in parents)
            {
                if (opaqueResults.Add(parent))
                {
                    pending.Enqueue(parent);
                }
            }
        }

        entries.UnionWith(opaqueResults);

        return entries;
    }

    // beam_ssa_type:opt_make_fun gives explicit parameters type any, while
    // captured values keep their own types. A single unrestricted exit makes
    // the join any and leaves no fun_type annotation before a following swap.
    private static bool HasUnrestrictedBranchReturn(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int exit,
        int arity,
        IReadOnlySet<int> opaqueImports
    )
    {
        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        int path = exit - 1;
        if (path >= start && body[path].Definition.Opcode == Deallocate)
        {
            path--;
        }

        var result = x0;
        if (path >= start && body[path] is { Definition.Opcode: Move, Operands: [var source, var target] }
            && target == x0 && source.Kind == BeamOperandParameters.Y)
        {
            result = source;
            path--;
        }

        if (path < start || body[path] is not { Definition.Opcode: Label, Operands: [var destination] })
        {
            return false;
        }

        // A failed range test with an integer left operand includes all
        // non-numeric terms and larger numbers. No write has changed X0.
        if (result == x0)
        {
            for (int index = start; index < path; index++)
            {
                if (body[index] is not
                    { Definition.Opcode: IsGreaterOrEqual, Operands: [var failure, var left, var right] })
                {
                    return false;
                }

                if (failure.Value != destination.Value || arity == 0)
                {
                    return false;
                }

                if (left.Kind == BeamOperandParameters.Integer && right == x0)
                {
                    return true;
                }

                if (left != x0 || right.Kind != BeamOperandParameters.Integer)
                {
                    return false;
                }
            }

            return false;
        }

        // Trace a saved value across the call whose result is dispatched.
        // An opaque result is independent of the saved Y register's type.
        int select = path - 1;
        while (select >= start && body[select].Definition.Opcode != SelectValue)
        {
            select--;
        }

        if (select <= start || body[select].Operands[0] != x0
            || !body[select].Operands.Any(operand => operand.Kind == BeamOperandParameters.Label
                && operand.Value == destination.Value)
            || body[select - 1].Definition.Opcode != ExternalCall)
        {
            return false;
        }

        for (int index = select - 2; index >= start; index--)
        {
            BeamInstruction instruction = body[index];
            switch (instruction.Definition.Opcode)
            {
                case Line:
                    continue;
                case Move:
                case Swap:
                    if (!TraceCallbackCopy(instruction, ref result))
                    {
                        return false;
                    }

                    continue;
                case Allocate:
                    return index == start && result.Kind == BeamOperandParameters.X
                        && result.Value < arity && result.Value < instruction.Operands[1].Value;
                case ExternalCall:
                    return result == x0 && opaqueImports.Contains((int)instruction.Operands[1].Value);
                default:
                    return false;
            }
        }

        return false;
    }

    private static int? ReadOutgoingClosureCopy(
        IReadOnlyList<BeamInstruction> body,
        int make,
        BeamOperand temporary
    )
    {
        for (int copy = make + 1; copy < body.Count; copy++)
        {
            if (body[copy] is not
                {
                    Definition.Opcode: Move,
                    Operands: [var source, { Kind: BeamOperandParameters.X, TypeIndex: null } outgoing]
                } || source != temporary)
            {
                if (!IsClosureArgumentSetup(body[copy]) || ReadsOrWrites(body[copy], temporary))
                {
                    return null;
                }

                continue;
            }

            if (outgoing == temporary)
            {
                return null;
            }

            for (int index = make + 1; index < copy; index++)
            {
                if (ReadsOrWrites(body[index], outgoing))
                {
                    return null;
                }
            }

            return IsClosureTemporaryDeadBeforeCall(
                body,
                copy + 1,
                temporary,
                outgoing
            ) ? copy : null;
        }

        return null;
    }

    private static bool IsClosureTemporaryDeadBeforeCall(
        IReadOnlyList<BeamInstruction> body,
        int start,
        BeamOperand temporary,
        BeamOperand outgoing
    )
    {
        bool overwritten = false;
        for (int index = start; index < body.Count; index++)
        {
            var instruction = body[index];
            if (instruction.Definition.Opcode is LocalCall or ExternalCall
                or TailLocalCall or TailExternalCall or TailLocalCallWithFrame or TailExternalCallWithFrame)
            {
                var arity = instruction.Operands[0].Value;

                return outgoing.Value < arity && (overwritten || temporary.Value >= arity);
            }

            if (!IsClosureArgumentSetup(instruction))
            {
                return false;
            }

            if (instruction.Definition.Opcode == Move)
            {
                var source = instruction.Operands[0];
                var destination = instruction.Operands[1];
                if (SameProjectionRegister(destination, outgoing)
                    || !overwritten && SameProjectionRegister(source, temporary))
                {
                    return false;
                }

                overwritten |= SameProjectionRegister(destination, temporary);
            }
        }

        return false;
    }

    private static bool ReadsOrWrites(BeamInstruction instruction, BeamOperand register) =>
        instruction.Definition.Opcode == Move
        && instruction.Operands.Any(operand => SameProjectionRegister(operand, register));

    private static bool IsClosureArgumentSetup(BeamInstruction instruction) =>
        instruction.Definition.Opcode is Line or InitYRegisters or TrimFrame
        || instruction is
        {
            Definition.Opcode: Move,
            Operands: [_, { Kind: BeamOperandParameters.X, TypeIndex: null }]
        };
}
