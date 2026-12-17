using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // Run after ScheduleRetiredCallInputs. Frame packing can introduce a register
    // cycle long after the first argument pass. Only fold adjacent moves in a
    // straight-line call chain. A line marker does not change X liveness.
    private byte[]? FoldPackedCallExchanges(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        var body = decoded.Body;
        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 1; index + 3 < body.Count; index++)
        {
            if (TryExchangeConsumedBuilderInputs(
                code,
                body,
                index,
                output,
                ref copied,
                out int release
            ))
            {
                index = release;
                continue;
            }

            if (body[index - 1].Definition.Opcode is not (LocalCall or ExternalCall)
                || body[index] is not
                {
                    Definition.Opcode: Move, Operands: [
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } saved,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } temporary]
                }
                || body[index + 1] is not
                {
                    Definition.Opcode: Move, Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } result, var target]
                }
                || !result.Value.IsZero || temporary.Value.IsZero || target != saved
                || FindSwapClosingMove(
                    body,
                    index + 2,
                    temporary,
                    result
                ) != index + 2)
            {
                continue;
            }

            output.Write(code.Span[copied..body[index].Offset]);
            output.WriteByte(Swap);
            WriteRegister(output, saved);
            WriteRegister(output, result);
            copied = body[index + 3].Offset;
            index += 2;
        }

        if (copied == 0)
        {
            return null;
        }

        highestOpcode = Math.Max(highestOpcode, Swap);
        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private bool TryExchangeConsumedBuilderInputs(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        int allocation,
        MemoryStream output,
        ref int copied,
        out int release
    )
    {
        const int frame = 2;
        release = allocation;
        if (body[allocation] is not { Definition.Opcode: Allocate, Operands: [var width, _] }
            || width.Value != frame || !ReadCallFrame(
                body,
                allocation + 1,
                body.Count,
                frame,
                out _,
                out release
            ))
        {
            return false;
        }

        // Two disjoint lifetimes share the low slot. The builder reads
        // the old input before its result becomes the next live root.
        BeamOperand x0 = new(BeamOperandParameters.X, 0);
        BeamOperand y0 = new(BeamOperandParameters.Y, 0);
        BeamOperand y1 = new(BeamOperandParameters.Y, 1);
        int producer = allocation + 1;
        while (producer < release && body[producer].Definition.Opcode is Line or Move)
        {
            producer++;
        }

        if (body[producer].Definition.Opcode == DynamicApply)
        {
            return TryRetainDynamicResult(
                code,
                body,
                producer,
                release,
                output,
                ref copied
            );
        }

        if (producer + 8 >= release || body[producer].Definition.Opcode is not (LocalCall or ExternalCall))
        {
            return false;
        }

        int exchange = producer + 1;
        while (exchange < release && body[exchange].Definition.Opcode is TestHeap or PutTuple or PutList)
        {
            if (body[exchange].Definition.Opcode != TestHeap
                && body[exchange].Operands[body[exchange].Definition.Opcode == PutTuple ? 0 : 2] is not
                { Kind: BeamOperandParameters.X, Value.Sign: > 0 })
            {
                return false;
            }

            exchange++;
        }

        bool folded = body[exchange] is { Definition.Opcode: Swap, Operands: [var saved, var result] }
            && saved == y1 && result == x0;
        if (exchange + 4 >= release || !(folded || IsMove(body[exchange], x0, y0)))
        {
            return false;
        }

        int setup = exchange + 1;
        bool consumedArgument = false;
        while (setup < release && body[setup] is
            { Definition.Opcode: Move, Operands: [var argument, { Kind: BeamOperandParameters.X, Value.Sign: > 0 }] }
            && (IsFrameCopyLiteral(argument) || folded && argument == y0))
        {
            consumedArgument |= argument == y0;
            setup++;
        }

        int after = setup;
        if (!folded)
        {
            if (setup + 2 >= release || !IsMove(body[setup], y1, x0)
                || body[setup + 1] is not { Definition.Opcode: InitYRegisters, Operands: [{ Value.IsOne: true }, var dead] }
                || dead != y1)
            {
                return false;
            }

            after += 2;
        }
        else if (!consumedArgument)
        {
            return false;
        }

        int create = SkipLines(after);
        var root = folded ? y0 : y1;
        var owner = folded ? y1 : y0;
        if (create + 2 >= release || body[create].Definition.Opcode is not (LocalCall or ExternalCall)
            || !IsMove(body[create + 1], x0, root))
        {
            return false;
        }

        int effect = create + 2;
        while (effect < release && body[effect] is
            { Definition.Opcode: Move, Operands: [var literal, { Kind: BeamOperandParameters.X, Value.Sign: > 0 }] }
            && IsFrameCopyLiteral(literal))
        {
            effect++;
        }

        effect = SkipLines(effect);
        if (effect + 2 >= release || body[effect].Definition.Opcode is not (LocalCall or ExternalCall)
            || body[effect + 1] is not
            { Definition.Opcode: Move, Operands: [var value, { Kind: BeamOperandParameters.X, Value.Sign: > 0 } argumentRegister] }
            || value != root)
        {
            return false;
        }

        int load = effect + 2;
        while (load < release && body[load] is
            { Definition.Opcode: Move, Operands: [var constant, { Kind: BeamOperandParameters.X, Value.Sign: > 0 }] }
            && IsFrameCopyLiteral(constant))
        {
            load++;
        }

        if (load >= release || !IsMove(body[load], owner, x0))
        {
            return false;
        }

        int last = SkipLines(load + 1);
        if (folded)
        {
            if (last + 2 != release || body[last].Definition.Opcode is not (LocalCall or ExternalCall)
                || !IsMove(body[last + 1], y0, x0) || body[release].Definition.Opcode != Deallocate)
            {
                return false;
            }

            if (!CanRelocateAcrossPackedCall(body[last]))
            {
                return false;
            }
        }
        else if (last != release || body[last].Definition.Opcode is not (TailExternalCallWithFrame or TailLocalCallWithFrame))
        {
            return false;
        }

        output.Write(code.Span[copied..body[exchange].Offset]);
        output.WriteByte(Swap);
        WriteRegister(output, y1);
        WriteRegister(output, x0);
        output.Write(code.Span[body[exchange + 1].Offset..body[setup].Offset]);
        WriteFrameInitialization(output, [0]);
        output.Write(code.Span[body[after].Offset..body[create + 1].Offset]);

        if (folded)
        {
            output.Write(code.Span[body[create + 1].Offset..body[load + 1].Offset]);
            output.WriteByte(Move);
            WriteRegister(output, y0);
            WriteRegister(output, y1);
            output.WriteByte(TrimFrame);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
            output.Write(code.Span[body[load + 1].Offset..body[release].Offset]);
            output.WriteByte(Deallocate);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
            copied = body[release + 1].Offset;
        }
        else
        {
            output.WriteByte(Move);
            WriteRegister(output, x0);
            WriteRegister(output, y0);
            output.Write(code.Span[body[create + 2].Offset..body[effect + 1].Offset]);
            output.WriteByte(Move);
            WriteRegister(output, y0);
            WriteRegister(output, argumentRegister);
            output.Write(code.Span[body[effect + 2].Offset..body[load].Offset]);
            output.WriteByte(Move);
            WriteRegister(output, y1);
            WriteRegister(output, x0);
            copied = body[load + 1].Offset;
        }

        return true;

        int SkipLines(int index)
        {
            while (index < body.Count && body[index].Definition.Opcode == Line)
            {
                index++;
            }

            return index;
        }
    }

    private bool CanRelocateAcrossPackedCall(BeamInstruction call)
    {
        if (call.Definition.Opcode != ExternalCall)
        {
            return call.Definition.Opcode == LocalCall;
        }

        int index = (int)call.Operands[1].Value;
        var import = imports.FirstOrDefault(item => (emittedImports?[item.Value] ?? item.Value) == index).Key;
        if (import.Module <= 0 || import.Function <= 0)
        {
            return false;
        }

        var names = atoms.OrderBy(item => item.Value).Select(item => item.Key).ToArray();

        return !BeamTrimBifs.IsPure(names[import.Module - 1], names[import.Function - 1], import.Arity);
    }

    private bool TryRetainDynamicResult(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        int producer,
        int release,
        MemoryStream output,
        ref int copied
    )
    {
        int call = release - 2;
        if (producer + 4 > call || body[release].Definition.Opcode != Deallocate
            || body[call] is not { Definition.Opcode: LocalCall or ExternalCall, Operands: [var arity, _] }
            || arity.Value < 3)
        {
            return false;
        }

        BeamOperand x0 = new(BeamOperandParameters.X, 0);
        BeamOperand x1 = new(BeamOperandParameters.X, 1);
        BeamOperand y0 = new(BeamOperandParameters.Y, 0);
        BeamOperand y1 = new(BeamOperandParameters.Y, 1);
        int start = producer + 1;
        bool original = IsMove(body[start], x0, x1);
        int argument = original ? start + 1 : start;
        if (!IsMove(body[call + 1], y0, x0)
            || body[argument] is not
            {
                Definition.Opcode: Move,
                Operands: [var source, { Kind: BeamOperandParameters.X, TypeIndex: null } register]
            } || source != y0 || register.Value < 2 || register.Value >= arity.Value
            || (original ? !CanRelocateAcrossPackedCall(body[call])
                : !IsMove(body[start + 1], x0, y0) || !IsMove(body[start + 2], y0, x1)))
        {
            return false;
        }

        int independent = start + (original ? 2 : 3);
        int load = independent;
        while (load < call && body[load] is
            { Definition.Opcode: Move, Operands: [var constant, { Kind: BeamOperandParameters.X } destination] }
            && (IsFrameCopyLiteral(constant) || constant.Kind == BeamOperandParameters.Nil)
            && destination.Value > 1 && destination.Value < arity.Value && destination != register)
        {
            load++;
        }

        if (load >= call || !IsMove(body[load], y1, x0)
            || !Enumerable.Range(load + 1, call - load - 1).All(i => body[i].Definition.Opcode == Line))
        {
            return false;
        }

        // Assign the long-lived value to the upper slot. When the dynamic
        // result survives, X1 first holds the old owner, closing the parallel
        // copy with a swap. Otherwise preserve the original low root.
        output.Write(code.Span[copied..body[start].Offset]);
        if (!original)
        {
            MoveRegister(y1, x1);
            MoveRegister(x0, y1);
        }

        MoveRegister(y0, register);
        if (original)
        {
            MoveRegister(x0, x1);
        }

        output.Write(code.Span[body[independent].Offset..body[load].Offset]);
        if (original)
        {
            MoveRegister(y1, x0);
            MoveRegister(y0, y1);
        }
        else
        {
            output.WriteByte(Swap);
            WriteRegister(output, x0);
            WriteRegister(output, x1);
        }

        output.WriteByte(TrimFrame);
        BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
        BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
        output.Write(code.Span[body[load + 1].Offset..body[release].Offset]);
        output.WriteByte(Deallocate);
        BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 1);
        copied = body[release + 1].Offset;

        return true;

        void MoveRegister(BeamOperand from, BeamOperand to)
        {
            output.WriteByte(Move);
            WriteRegister(output, from);
            WriteRegister(output, to);
        }
    }

    private sealed partial class GeneralEmitter
    {
        // A fresh reference used by both a list and a map remains in X0.
        // Only the incoming value crosses the call. Build the spine backwards
        // once all of its operands are available.
        private bool TryEmitSharedListMap(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable shared, Value: Expr.Call
                            { DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments: [] } producer
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable list, Value: Expr.List
                            { Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable first] }, Expr.Variable second] }
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Map { Base: null } map },
                            Expr.Call { Arguments: [Expr.Variable value] } tail]
                    }
                }]
                || !DistinctBindings(
                    input,
                    shared,
                    list,
                    result
                ) || !owner.ResolvesErlangBif(producer)
                || first.Name != shared.Name || second.Name != input.Name || value.Name != result.Name
                || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return false;
            }

            var fields = new SortedDictionary<Atom, int>(MapKeyOrder);
            foreach (var field in map.Fields)
            {
                if (field.Exact || field.Key is not Expr.Literal { Value: Atom key } || field.Value is not Expr.Variable source
                    || source.Name != shared.Name && source.Name != list.Name || !fields.TryAdd(key, source.Name == shared.Name ? 0 : 1))
                {
                    return false;
                }
            }

            if (!fields.Values.Contains(0) || !fields.Values.Contains(1))
            {
                return false;
            }

            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            Call(ErlangModuleNames.Module, producer.Function, 0);
            EmitOwnedRecordHeap(3 + 2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            EmitListCell(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.Op(PutMapAssoc, LabelTag, 0);
            owner.LiteralOperand(new MapTerm([]));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Count * 2);
            foreach (var (key, register) in fields)
            {
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, register);
            }

            EmitBranchTail(tail, 1, location);

            return true;
        }

        private bool TryEmitReturnedProjectionChain(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } clause]
                || clause.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable)
                || sequence.Items.Count < 3
                || sequence.Items[0] is not Expr.Match { Pattern: Pattern.Variable first, Value: Expr.Call initial }
                || sequence.Items[^2] is not Expr.Match { Pattern: Pattern.Tuple tuple } match
                || sequence.Items[^1] is not Expr.Variable returned
                || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, parameters) || !BindOnce(names, first)
                || ReadEntryCall(initial, parameters.Select(parameter => parameter.Name).ToArray()) is not { } start)
            {
                return false;
            }

            var calls = new List<EntryCall> { start };
            string input = first.Name;
            for (int index = 1; index < sequence.Items.Count - 2; index++)
            {
                if (sequence.Items[index] is not Expr.Match { Pattern: Pattern.Variable next } step
                    || ReadProjectionChain(step.Value, input) is not { } chain || !BindOnce(names, next))
                {
                    return false;
                }

                calls.AddRange(chain);
                input = next.Name;
            }

            if (ReadProjectionChain(match.Value, input) is not { } last)
            {
                return false;
            }

            calls.AddRange(last);
            int selected = -1;
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                if (IsEffectWildcard(tuple.Items[index]))
                {
                    continue;
                }

                if (tuple.Items[index] is not Pattern.Variable field || !BindOnce(names, field))
                {
                    return false;
                }

                if (field.Name == returned.Name)
                {
                    selected = index;
                }
            }

            if (selected < 0)
            {
                return false;
            }

            int failure = Label();
            EmitFrameAllocation(function.Arity, 0);
            var at = EmitProjectionChain(calls.ToArray());
            EmitTupleArityGuard(0, tuple.Items.Count, failure);
            owner.EmitTuplePart(0, selected, 0);
            owner.EmitFrameReturn(0);
            Mark(failure);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
