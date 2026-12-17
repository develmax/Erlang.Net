using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private HashSet<int> ReadLocationNeutralExternalImports()
    {
        if (!atoms.TryGetValue(ErlangModuleNames.Module, out int erlang))
        {
            return [];
        }

        var atomNames = atoms.OrderBy(entry => entry.Value).Select(entry => entry.Key).ToArray();

        return imports.Where(entry => entry.Key.Module == erlang
            && IsSafeExternalBif(atomNames[entry.Key.Function - 1], entry.Key.Arity))
            .Select(entry => entry.Value).ToHashSet();
    }

    // A straight-line construction can keep both arguments and nonthrowing
    // BIF values across a call. Assign roots by definition order, then turn
    // the Y numbers as in beam_ssa_pre_codegen. Stop at a full trim or exit:
    // a partial trim or another predecessor would need its own slot mapping.
    private byte[]? OrderSavedConstructorInputs(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(BifZero)
            || !code.Span.Contains(ExternalCall)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var (body, operands) = decoded;
        var safe = ReadLocationNeutralExternalImports();
        if (safe.Count == 0 || body.Any(item => item.Definition.Opcode is DebugLine or ExecutableLine))
        {
            return null;
        }

        var x0 = new BeamOperand(BeamOperandParameters.X, 0);
        using var output = new MemoryStream(code.Length);
        int copied = 0;
        for (int entry = 0; entry + 6 < body.Count; entry++)
        {
            if (body[entry] is not { Definition.Opcode: Allocate, Operands: [var width, var live] }
                || width.Value < 1 || width.Value > BeamOperandParameters.MaximumRegister)
            {
                continue;
            }

            int size = (int)width.Value;
            int start = entry + 1;
            int producer = start + size - 1;
            if (producer + 4 >= body.Count || body[producer] is not
                {
                    Definition.Opcode: BifZero, Operands: [var bif, { Kind: BeamOperandParameters.Y } saved]
                } || !safe.Contains((int)bif.Value) || !IsArgumentSaveRun(start, producer, live)
                || ReadFrameRootOrder(
                    body,
                    start,
                    producer + 1,
                    size
                ) is not { } slots)
            {
                continue;
            }

            int first = producer + 1;
            int call = body[first].Definition.Opcode == Line ? first + 1 : first;
            if (body[call].Definition.Opcode != ExternalCall || !IsSafeExternalBifCall(body[call], safe)
                || !body[call].Operands[0].Value.IsZero || call + 4 >= body.Count
                || body[call + 1].Definition.Opcode != TestHeap || body[call + 2].Definition.Opcode is not (PutList or PutTuple))
            {
                continue;
            }

            int beginMoves = call + 3;
            int end = beginMoves;
            while (end < body.Count && body[end].Definition.Opcode == Move)
            {
                end++;
            }

            if (end + 2 >= body.Count)
            {
                continue;
            }

            bool projection = IsImmediateHead(call, saved);
            bool fullTrim = body[end] is { Definition.Opcode: TrimFrame, Operands: [var removed, { Value.IsZero: true }] }
                && removed == width;
            int line = fullTrim ? end + 1 : end;
            int target = body[line].Definition.Opcode == Line ? line + 1 : line;
            if (!projection && !(fullTrim && body[target].Definition.Opcode is LocalCall or ExternalCall
                || !fullTrim && body[target] is
                {
                    Definition.Opcode: TailLocalCallWithFrame or TailExternalCallWithFrame,
                    Operands: [_, _, var frame]
                } && frame == width))
            {
                continue;
            }

            // Call argument copies are independent of one another when
            // their sources are constants or Y values. Preserve chains.
            var moves = Enumerable.Range(beginMoves, end - beginMoves).ToArray();
            if (moves.Any(i => body[i].Operands is not [_, { Kind: BeamOperandParameters.X }]))
            {
                continue;
            }

            if (moves.Length > 1 && moves.All(i => body[i].Operands[0].Kind != BeamOperandParameters.X)
                && moves.Select(i => body[i].Operands[1]).Distinct().Count() == moves.Length
                && moves.Select(i => body[i].Operands[1].Value).SequenceEqual(moves.Select(i => body[i].Operands[1].Value).Order()))
            {
                Array.Reverse(moves);
            }

            output.Write(code.Span[copied..body[start].Offset]);
            foreach (int i in Enumerable.Range(start, size - 1).OrderByDescending(i => body[i].Operands[0].Value))
            {
                EmitMapped(i);
            }

            EmitMapped(producer);
            EmitMapped(call);
            if (projection)
            {
                output.WriteByte(Move);
                BeamCompactWriter.Write(output, YRegisterTag, slots[(int)saved.Value]);
                WriteRegister(output, x0);
                copied = body[call + 4].Offset;
            }
            else
            {
                EmitMapped(call + 1);
                EmitMapped(call + 2);
                foreach (int move in moves)
                {
                    EmitMapped(move);
                }

                if (fullTrim)
                {
                    EmitMapped(end);
                }

                // call_line/3 leaves a local tail or a safe external call
                // unannotated. Preserve the shared line at a throwing call.
                if (first != call && line == target && body[target].Definition.Opcode != TailLocalCallWithFrame
                    && !IsSafeExternalBifCall(body[target], safe))
                {
                    EmitMapped(first);
                }

                copied = body[line].Offset;
            }

            entry = end;

            void EmitMapped(int index)
            {
                int from = body[index].Offset;
                int to = body[index + 1].Offset;
                int operand = FirstStackOperandAtOrAfter(operands, from);
                while (operand < operands.Count && operands[operand].Start < to)
                {
                    var (offset, next, slot) = operands[operand++];
                    output.Write(code.Span[from..offset]);
                    BeamCompactWriter.Write(output, YRegisterTag, slots[slot]);
                    from = next;
                }

                output.Write(code.Span[from..to]);
            }
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return RebuildLineTable(output.ToArray(), labelCount);

        bool IsArgumentSaveRun(int start, int end, BeamOperand live)
        {
            for (int i = start; i < end; i++)
            {
                if (body[i] is not
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.X } input, { Kind: BeamOperandParameters.Y }]
                    } || input.Value >= live.Value || i > start && input.Value <= body[i - 1].Operands[0].Value)
                {
                    return false;
                }
            }

            return true;
        }

        bool IsImmediateHead(int call, BeamOperand saved) =>
            call + 5 < body.Count && body[call + 1].Operands[0].Value == 2
            && body[call + 2] is { Definition.Opcode: PutList, Operands: [var head, var tail, var list] }
            && head == saved && tail == x0 && list == x0
            && body[call + 3] is { Definition.Opcode: BifOne, Operands: [_, var import, var input, var destination] }
            && input == x0 && destination == x0
            && atoms.TryGetValue(ErlangModuleNames.Module, out int erlang)
            && atoms.TryGetValue(AutoImportNames.Hd, out int hd)
            && imports.TryGetValue((erlang, hd, 1), out int index) && index == import.Value
            && body[call + 4].Definition.Opcode == Deallocate && body[call + 5].Definition.Opcode == Return;
    }

    // A safe BIF has no location of its own. If the next caller
    // inherited its line, carry the location across list construction
    // and frame cleanup, stopping before any observable instruction.
    private static int? ReadListCallLocationTarget(
        IReadOnlyList<BeamInstruction> body,
        int call,
        int end,
        HashSet<int> safeImports
    )
    {
        if (body[call].Definition.Opcode != ExternalCall || !IsSafeExternalBifCall(body[call], safeImports))
        {
            return null;
        }

        bool constructed = false;
        for (int next = call + 1; next < end; next++)
        {
            switch (body[next].Definition.Opcode)
            {
                case TestHeap:
                case InitYRegisters:
                case TrimFrame:
                    continue;
                case PutList:
                    constructed = true;
                    continue;
                case LocalCall when constructed:
                    return next;
                default:
                    return null;
            }
        }

        return null;
    }

    private bool CanDropSafeCallLine(
        IReadOnlyList<BeamInstruction> body,
        int call,
        HashSet<int> safeImports
    )
    {
        if (!IsSafeExternalBifCall(body[call], safeImports))
        {
            return false;
        }

        if (body[call].Definition.Opcode != ExternalCall)
        {
            return true;
        }

        // An adjacent throwing call may have reused this location. Retain it unless
        // the fallthrough has a fresh line or reaches return through safe instructions.
        for (int next = call + 1; next < body.Count; next++)
        {
            BeamInstruction instruction = body[next];
            switch (instruction.Definition.Opcode)
            {
                // beam_ssa_codegen:call_line(tail, local, _) emits no
                // location. A local tail transfer cannot inherit this one.
                case Line or Return or TailLocalCall or TailLocalCallWithFrame:
                    return true;
                case Move or Swap or TestHeap or PutList or PutTuple or InitYRegisters or TrimFrame or Deallocate:
                    continue;
                case PutMapAssoc when instruction.Operands is
                    [
                    { Kind: BeamOperandParameters.Failure },
                    { Kind: BeamOperandParameters.LiteralValue } map,
                        ..,
                    ] && ExternalTermFormat.Decode(literalBytes[(int)map.Value]) is MapTerm:
                    continue;
                case BifZero when safeImports.Contains((int)instruction.Operands[0].Value):
                case ExternalCall when IsSafeExternalBifCall(instruction, safeImports):
                    continue;
                case TailExternalCall or TailExternalCallWithFrame:
                    return IsSafeExternalBifCall(instruction, safeImports);
                default:
                    return false;
            }
        }

        return false;
    }

    private static bool IsSafeExternalBifCall(BeamInstruction instruction, HashSet<int> safeImports) =>
        instruction.Definition.Opcode is (ExternalCall or TailExternalCall or TailExternalCallWithFrame)
        && safeImports.Contains((int)instruction.Operands[1].Value);

    // The nonthrowing BIFs from OTP 29.1.1 erl_bifs:is_safe/3.
    private static bool IsSafeExternalBif(string name, int arity) => (name, arity) switch
    {
        (AutoImportNames.Date or AutoImportNames.Get or ErlangCookieNames.Get or AutoImportNames.GroupLeader
            or AutoImportNames.IsAlive or AutoImportNames.MakeRef or AutoImportNames.Node or AutoImportNames.Nodes
            or PortNames.Ports or AutoImportNames.PreLoaded or AutoImportNames.Processes or AutoImportNames.Registered
            or AutoImportNames.Self or AutoImportNames.Time, 0) => true,
        (AutoImportNames.Get or AutoImportNames.GetKeys or AutoImportNames.IsAtom or AutoImportNames.IsBoolean
            or AutoImportNames.IsBinary or ErlangModuleNames.IsBitString or AutoImportNames.IsFloat
            or AutoImportNames.IsFunction or AutoImportNames.IsInteger or AutoImportNames.IsList
            or AutoImportNames.IsMap or AutoImportNames.IsNumber or AutoImportNames.IsPid or AutoImportNames.IsPort
            or AutoImportNames.IsRecord or AutoImportNames.IsReference or AutoImportNames.IsTuple
            or AutoImportNames.TermToBinary, 1) => true,
        (ErlangOperators.NumericNotEqual or ErlangOperators.Less or ErlangOperators.ExactNotEqual
            or ErlangOperators.ExactEqual or ErlangOperators.LessOrEqual or ErlangOperators.NumericEqual
            or ErlangOperators.Greater or ErlangOperators.GreaterOrEqual or AutoImportNames.Max
            or AutoImportNames.Min, 2) => true,
        _ => false,
    };
}
