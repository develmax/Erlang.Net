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
