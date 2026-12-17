using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ScheduleBoundedTailCounter(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(GcBifTwo)
            || !atoms.TryGetValue(ErlangModuleNames.Module, out int erlangAtom)
            || !atoms.TryGetValue(ErlangOperators.Plus, out int plusAtom)
            || !imports.TryGetValue((erlangAtom, plusAtom, 2), out int addition)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        BeamOperand x0 = new(BeamOperandParameters.X, 0);
        using var output = new MemoryStream(code.Length);
        int copied = 0;
        int entry = -1;
        for (int call = 0; call < body.Count; call++)
        {
            if (body[call].Definition.Opcode == FunctionInfo)
            {
                entry = call + 1;
                continue;
            }

            if (entry < 0 || body[entry] is not { Definition.Opcode: Label, Operands: [var function] }
                || body[call] is not
                {
                    Definition.Opcode: TailLocalCallWithFrame,
                    Operands: [var arity, var target, var width]
                }
                || target.Value != function.Value || arity.Value < 3
                || arity.Value > BeamOperandParameters.MaximumRegister || width.Value != arity.Value - 1)
            {
                continue;
            }

            int count = (int)arity.Value;
            int start = call - count - 1;
            var destination = new BeamOperand(BeamOperandParameters.X, count - 1);
            if (start <= entry || body[start] is not
                {
                    Definition.Opcode: GcBifTwo,
                    Operands:
                    [
                    { Kind: BeamOperandParameters.Failure, Value.IsZero: true },
                    { Value.IsZero: true },
                        var operation,
                    { Kind: BeamOperandParameters.Y, TypeIndex: int type } counter,
                    { Kind: BeamOperandParameters.Integer, Value.IsOne: true },
                        var result
                    ]
                }
                || operation.Value != addition || result != x0 || type < 0 || type >= typeBits.Count
                || typeBits[type] is not (IntegerTypeBits, long _, long _, null)
                || !IsMove(body[start + 1], x0, destination))
            {
                continue;
            }

            var byDestination = new int[count - 1];
            Array.Fill(byDestination, -1);
            var reads = new HashSet<int> { (int)counter.Value };
            int literalCount = 0;
            for (int index = start + 2; index < call; index++)
            {
                if (body[index] is not
                    {
                        Definition.Opcode: Move,
                        Operands: [var input, { Kind: BeamOperandParameters.X, TypeIndex: null } argument]
                    }
                    || argument.Value >= count - 1 || byDestination[(int)argument.Value] >= 0)
                {
                    break;
                }

                if (input is { Kind: BeamOperandParameters.Y, TypeIndex: null } && input.Value < width.Value
                    && reads.Add((int)input.Value))
                {
                    byDestination[(int)argument.Value] = index;
                }
                else if (input is { Kind: BeamOperandParameters.Atom, TypeIndex: null } && literalCount == 0)
                {
                    byDestination[(int)argument.Value] = index;
                    literalCount++;
                }
                else
                {
                    break;
                }
            }

            if (counter.Value >= width.Value || literalCount != 1 || byDestination.Contains(-1))
            {
                continue;
            }

            // The collecting BIF reads the old frame with an empty X prefix.
            // Its result is the final tail argument, and no sibling copy reads X.
            int oldDestination = body[start + 1].Offset - 1;
            if (code.Span[oldDestination] != XRegisterTag)
            {
                continue;
            }

            int[] order = IndependentCallMoveOrder(count - 1).Select(index => byDestination[index]).ToArray();
            SortOutgoingStackLoads(body, order);
            output.Write(code.Span[copied..oldDestination]);
            WriteRegister(output, destination);
            foreach (int index in order)
            {
                output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
            }

            copied = body[call].Offset;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private static byte[]? OrderIndependentStackStores(ReadOnlyMemory<byte> code, IReadOnlyList<BeamInstruction> body)
    {
        using var output = new MemoryStream();
        int copied = 0;
        for (int start = 0; start + 1 < body.Count; start++)
        {
            if (!IsStackStore(body[start]))
            {
                continue;
            }

            int end = start + 1;
            while (end + 1 < body.Count && IsStackStore(body[end]))
            {
                end++;
            }

            if (end - start > 1)
            {
                // All sources are X registers, so a later write to the same Y slot
                // makes the earlier store dead throughout this run.
                IEnumerable<int> original = Enumerable.Range(start, end - start);
                int[] order = original.GroupBy(index => body[index].Operands[1].Value)
                    .OrderBy(stores => stores.Key)
                    .Select(stores => stores.Last())
                    .ToArray();
                if (!order.SequenceEqual(original))
                {
                    output.Write(code.Span[copied..body[start].Offset]);
                    foreach (int index in order)
                    {
                        output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
                    }

                    copied = body[end].Offset;
                }
            }

            start = end - 1;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        static bool IsStackStore(BeamInstruction instruction) => instruction is
        {
            Definition.Opcode: Move,
            Operands: [{ Kind: BeamOperandParameters.X }, { Kind: BeamOperandParameters.Y }]
        };
    }

    private byte[]? OrderTrimmedCallResultArguments(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !code.Span.Contains(TrimFrame)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        return OrderIndependentCallArguments(code, decoded.Body, completeTrimsOnly: true);
    }

    private byte[]? OrderFinalSplitStackArguments(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled
            || !(code.Span.Contains(InitYRegisters) || code.Span.Contains(Send) || code.Span.Contains(PutTuple))
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        return OrderIndependentCallArguments(
            code,
            decoded.Body,
            completeTrimsOnly: false,
            splitStackOnly: true
        );
    }

    private byte[]? OrderDictionaryListArguments(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(BifOne) || !code.Span.Contains(PutList)
            || !atoms.TryGetValue(ErlangModuleNames.Module, out int erlang)
            || !atoms.TryGetValue(AutoImportNames.Get, out int get)
            || !imports.TryGetValue((erlang, get, 1), out int import)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { } decoded)
        {
            return null;
        }

        return OrderIndependentCallArguments(
            code,
            decoded.Body,
            completeTrimsOnly: false,
            dictionaryLookupImport: emittedImports?[import] ?? import
        );
    }

    private static int[]? ReadDictionaryListArgumentOrder(
        IReadOnlyList<BeamInstruction> body,
        int end,
        int arity,
        int lookupImport
    )
    {
        if (arity < 4 || arity >= FirstReservedXRegister)
        {
            return null;
        }

        int count = arity - 2;
        int start = end - count;
        int constructor = start - 1;
        if (constructor < 1 || body[constructor] is not
            {
                Definition.Opcode: PutList,
                Operands: [_, _, { Kind: BeamOperandParameters.X, TypeIndex: null } list]
            } || list.Value <= 0 || list.Value >= arity)
        {
            return null;
        }

        var byDestination = new Dictionary<int, int>();
        for (int index = start; index < end; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move,
                    Operands:
                    [
                    {
                        Kind: BeamOperandParameters.Atom or BeamOperandParameters.Nil or BeamOperandParameters.Integer
                            or BeamOperandParameters.LiteralValue, TypeIndex: null
                    },
                    { Kind: BeamOperandParameters.X, TypeIndex: null } destination
                    ]
                } || destination.Value <= 0 || destination.Value >= arity || destination == list
                || !byDestination.TryAdd((int)destination.Value, index))
            {
                return null;
            }
        }

        int producer = constructor;
        for (; producer >= 0 && body[producer].Definition.Opcode == PutList; producer--)
        {
            if (body[producer].Operands[^1] is { Kind: BeamOperandParameters.X, Value.IsZero: true })
            {
                return null;
            }
        }

        if (producer > 0 && body[producer] is { Definition.Opcode: TestHeap, Operands: [_, { Value.IsOne: true }] })
        {
            producer--;
        }

        if (producer < 0 || !IsInfallibleDictionaryLookup(body[producer], lookupImport))
        {
            return null;
        }

        // The lookup already owns X0, and the final cons owns one other
        // argument. setup_args omits identity copies before order_moves.
        int[] present = byDestination.OrderBy(entry => entry.Key).Select(entry => entry.Value).ToArray();

        return IndependentCallMoveOrder(count).Select(index => present[index]).ToArray();
    }

    private static byte[]? OrderIndependentCallArguments(ReadOnlyMemory<byte> code, IReadOnlyList<BeamInstruction> body) =>
        OrderIndependentCallArguments(code, body, completeTrimsOnly: false);

    private static byte[]? OrderIndependentCallArguments(
        ReadOnlyMemory<byte> code,
        IReadOnlyList<BeamInstruction> body,
        bool completeTrimsOnly,
        bool splitStackOnly = false,
        int dictionaryLookupImport = -1
    )
    {
        bool onlyFinalCopies = splitStackOnly && !code.Span.Contains(InitYRegisters);
        using var output = new MemoryStream();
        int copied = 0;
        for (int call = 0; call < body.Count; call++)
        {
            int extraArguments = body[call].Definition.Opcode switch
            {
                LocalCall or TailLocalCall or TailLocalCallWithFrame => 0,
                ExternalCall or TailExternalCall or TailExternalCallWithFrame => 0,
                DynamicApply or TailDynamicApply => 2,
                _ => -1
            };
            if (extraArguments < 0)
            {
                continue;
            }

            int end = call;
            while (end > 0 && body[end - 1].Definition.Opcode == Line)
            {
                end--;
            }

            int arity = (int)body[call].Operands[0].Value + extraArguments;
            if (dictionaryLookupImport >= 0)
            {
                if (body[call].Definition.Opcode == ExternalCall && call - end <= 1
                    && ReadDictionaryListArgumentOrder(
                        body,
                        end,
                        arity,
                        dictionaryLookupImport
                    ) is { } dictionaryOrder)
                {
                    WriteMoves(end - dictionaryOrder.Length, end, dictionaryOrder);
                }

                continue;
            }


            if (splitStackOnly && body[call].Definition.Opcode is (TailLocalCall or TailExternalCall
                or TailLocalCallWithFrame or TailExternalCallWithFrame)
                && ReadFinalIndependentCopies(body, end, arity) is { } finalOrder)
            {
                WriteMoves(end - finalOrder.Length, end, finalOrder);
                continue;
            }

            if (onlyFinalCopies)
            {
                continue;
            }

            if (!completeTrimsOnly && extraArguments == 0 && arity == 3
                && end >= 3 && IsIndependentArithmeticResultSetup(body, end))
            {
                WriteMoves(end - 2, end, [end - 1, end - 2]);
                continue;
            }

            if (!completeTrimsOnly && body[call].Definition.Opcode is (LocalCall or ExternalCall)
                && ReadSplitStackArgumentOrder(body, end, arity) is { } splitOrder)
            {
                WriteMoves(end - arity - 1, end - 2, splitOrder);
                continue;
            }

            if (splitStackOnly && body[call].Definition.Opcode is (LocalCall or ExternalCall)
                && ReadClearedCallResultArgumentOrder(body, end, arity) is { } clearedOrder)
            {
                WriteMoves(end - arity - 1, end - 1, clearedOrder);
                continue;
            }

            if (splitStackOnly)
            {
                continue;
            }

            if (!completeTrimsOnly && extraArguments == 0 && ReadForwardedResultOrder(body, end, arity) is { } forwarded)
            {
                WriteMoves(end - forwarded.Length, end, forwarded);
                continue;
            }

            // The Y-to-Y moves are relocations inserted by beam_trim.
            // Preceding Y-to-X argument loads still use the original frame.
            if (completeTrimsOnly && extraArguments == 0 && arity >= 3 && end > arity
                && body[call].Definition.Opcode is (LocalCall or ExternalCall)
                && body[end - 1] is { Definition.Opcode: TrimFrame, Operands: [_, var survivingSlots] }
                && survivingSlots.Value > 0)
            {
                int boundary = end - 1;
                while (boundary > 0 && body[boundary - 1] is
                    {
                        Definition.Opcode: Move,
                        Operands: [{ Kind: BeamOperandParameters.Y }, { Kind: BeamOperandParameters.Y }]
                    })
                {
                    boundary--;
                }

                if (ReadForwardedResultOrder(body, boundary, arity) is { } partialTrim)
                {
                    WriteMoves(boundary - partialTrim.Length, boundary, partialTrim);
                    continue;
                }

                int first = boundary - arity;
                if (boundary < end - 1 && first >= 0 && IsCompleteStackSetup(body, first, boundary))
                {
                    int[] stackOrder = Enumerable.Range(first, arity).ToArray();
                    SortOutgoingStackLoads(body, stackOrder);
                    WriteMoves(first, boundary, stackOrder);
                }

                continue;
            }

            int discardedSlots = 0;
            if (completeTrimsOnly && extraArguments == 0 && end > 0
                && body[call].Definition.Opcode is (LocalCall or ExternalCall)
                && body[end - 1] is
                {
                    Definition.Opcode: TrimFrame,
                    Operands: [{ Value: var removed }, { Value.IsZero: true }]
                } && removed > 0)
            {
                discardedSlots = (int)removed;
                end--;
                while (end > 0 && body[end - 1].Definition.Opcode == Line)
                {
                    end--;
                }
            }

            if (completeTrimsOnly && discardedSlots == 0)
            {
                continue;
            }

            int start = end;
            while (start > 0 && body[start - 1] is
                { Definition.Opcode: Move, Operands: [_, { Kind: BeamOperandParameters.X }] })
            {
                start--;
            }

            int count = end - start;
            if (!completeTrimsOnly && count == arity - 2 && count >= 2
                && body[call].Definition.Opcode == TailLocalCallWithFrame
                && WriteCarriedCons(start, end, arity))
            {
                continue;
            }

            if (discardedSlots > 0)
            {
                if (ReadForwardedResultOrder(body, end, arity) is { } fullTrim)
                {
                    WriteMoves(end - fullTrim.Length, end, fullTrim);
                    continue;
                }

                // A literal used only by the following call needs no stack
                // slot. Finish the list and trim before materializing X0.
                if (count == 1 && start >= 2 && body[end].Definition.Opcode == TrimFrame
                    && body[start - 2] is { Definition.Opcode: PutList, Operands: [{ Kind: BeamOperandParameters.Y }, _, var cell] }
                    && body[start - 1] is { Definition.Opcode: PutList, Operands: [_, var tail, _] }
                    && cell == tail && body[start].Operands is [{ TypeIndex: null } literal, var literalDestination]
                    && IsBareX0(literalDestination) && IsNonRegisterValue(literal))
                {
                    WriteMoves(start, end + 1, [end, start]);
                    continue;
                }

                // A full trim can renumber Y slots after beam_block has
                // ordered them. Only replay order_moves for independent
                // arguments with a single stack source. A second stack
                // load requires the pre-trim order, as does an X chain.
                if (count >= 2 && count < arity && start > 0
                    && body[start - 1].Definition.Opcode == GetTupleElement
                    && HasSingleStackInput(body, start, end)
                    && ReadPartialCallCopies(
                        body,
                        start,
                        end,
                        arity,
                        includeStack: true
                    ) is { } partial)
                {
                    WriteMoves(start, end, partial);
                    continue;
                }

                if (count >= 3 && count == arity
                    && ReadCallResultArgumentMoveOrder(
                        body,
                        start,
                        call,
                        arity,
                        discardedSlots
                    ) is { } trimmedOrder)
                {
                    WriteMoves(start, end, trimmedOrder);
                }

                continue;
            }

            if (count == 2 && body[call].Definition.Opcode is (LocalCall or ExternalCall)
                && (WriteProjectedCopies(start, end, arity) || WriteSavedProjectionInputs(start, end, arity)))
            {
                continue;
            }

            if (count == 2 && arity == 2 && extraArguments == 0
                && ReadSavedCallResultArguments(
                    body,
                    start,
                    end,
                    call,
                    out var kept
                ) is { } pair
                && kept is not null)
            {
                // The isolated receiver copy preceded delayed result storage in
                // SSA. The resulting temporary feeds X0 before the literal X1.
                int receiverMove = pair[0] == start ? start + 1 : start;
                WriteMoves(start, end, [receiverMove, pair[0]]);
                continue;
            }

            if (extraArguments == 0 && count == arity && count >= 3
                && ReadSavedCallResultArguments(
                    body,
                    start,
                    end,
                    call,
                    out var receiver
                ) is { } savedOrder)
            {
                if (receiver is null)
                {
                    WriteMoves(start, end, savedOrder);
                }
                else
                {
                    var argument = new BeamOperand(BeamOperandParameters.X, 0);
                    var scratch = new BeamOperand(BeamOperandParameters.X, 1);
                    output.Write(code.Span[copied..body[start].Offset]);
                    output.WriteByte(Move);
                    WriteRegister(output, receiver);
                    WriteRegister(output, scratch);
                    foreach (int index in savedOrder[..^1])
                    {
                        output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
                    }

                    output.WriteByte(Move);
                    WriteRegister(output, scratch);
                    WriteRegister(output, argument);
                    int last = savedOrder[^1];
                    output.Write(code.Span[body[last].Offset..body[last + 1].Offset]);
                    copied = body[end].Offset;
                }

                continue;
            }

            if (extraArguments == 0 && count >= 2
                && FindOutgoingResultSave(
                    body,
                    start,
                    end - 1,
                    arity
                ) is int save)
            {
                int[] retained = Enumerable.Range(start, count - 1).Where(index => index != save).ToArray();
                WriteMoves(start, end, retained);
                continue;
            }

            if (count >= 2 && count < arity && extraArguments == 0 && start > 0
                && body[start - 1].Definition.Opcode is GetTupleElement or Allocate or PutList or PutTuple
                && ReadPartialCallCopies(
                    body,
                    start,
                    end,
                    arity
                ) is { } copies)
            {
                WriteMoves(start, end, copies);
                continue;
            }

            // setup_args omits the identity assignment to X0 when the
            // previous call supplies the first argument. Only literal
            // sources can enter this path, so no chain can read a clobbered X.
            bool forwardedResult = extraArguments == 0 && count == arity - 1 && start > 0
                && body[start - 1].Definition.Opcode is (LocalCall or ExternalCall);
            bool forwardedParameters = start >= 2
                && body[call].Definition.Opcode is (TailLocalCall or TailExternalCall)
                && body[start - 1].Definition.Opcode == Label
                && body[start - 2] is { Definition.Opcode: FunctionInfo, Operands: [_, _, var incoming] }
                && incoming.Value == arity - count;
            if (count >= 2 && count < arity && (forwardedResult || forwardedParameters)
                && TryReadForwardedLiteralOrder(
                    body,
                    start,
                    end,
                    arity,
                    out int[] literalOrder
                ))
            {
                WriteMoves(start, end, literalOrder);
                continue;
            }

            if (count < 2 || count > arity
                || start > 0 && body[start - 1].Definition.Opcode == Move)
            {
                continue;
            }

            if (count >= 3 && count == arity && extraArguments == 0
                && ReadCallResultArgumentMoveOrder(
                    body,
                    start,
                    call,
                    count
                ) is { } resultOrder)
            {
                WriteMoves(start, end, resultOrder);
                continue;
            }

            if (count == 3 && arity == count
                && ReadNestedTailCallMoveOrder(body, start, call) is { } nestedOrder)
            {
                WriteMoves(start, end, nestedOrder);
                continue;
            }

            bool retainedResult = forwardedResult && !CallFollowsFrameTrim(body, start - 1);
            BeamOperand? constructed = null;
            if (count != arity && !retainedResult)
            {
                if (start == 0)
                {
                    continue;
                }

                BeamInstruction constructor = body[start - 1];
                constructed = constructor.Definition.Opcode switch
                {
                    PutTuple => constructor.Operands[0],
                    PutList or BifZero => constructor.Operands[^1],
                    _ => null
                };
                if (constructed is not { Kind: BeamOperandParameters.X } || constructed.Value >= arity)
                {
                    continue;
                }
            }

            // An instruction can already have defined one outgoing register. Order only
            // the remaining moves, provided they do not depend on their destinations.
            // An immediately preceding call can already have supplied X0.
            var byDestination = new int[arity];
            Array.Fill(byDestination, -1);
            bool hasNonStackSource = false;
            bool independent = true;
            for (int index = start; index < end; index++)
            {
                BeamOperand source = body[index].Operands[0];
                BeamOperand destination = body[index].Operands[1];
                if (destination.Value >= arity || byDestination[(int)destination.Value] >= 0
                    || source.Kind == BeamOperandParameters.X && source.Value < arity)
                {
                    independent = false;
                    break;
                }

                byDestination[(int)destination.Value] = index;
                hasNonStackSource |= source.Kind != BeamOperandParameters.Y;
            }

            if (!independent || (retainedResult ? hasNonStackSource || byDestination[0] >= 0 : !hasNonStackSource && constructed is null)
                || constructed is not null && (byDestination[(int)constructed.Value] >= 0 || byDestination[0] < 0))
            {
                continue;
            }

            int[] present = count == arity ? byDestination : byDestination.Where(index => index >= 0).ToArray();
            int[] order;
            if (retainedResult)
            {
                order = present.OrderBy(index => body[index].Operands[0].Value).ToArray();
            }
            else
            {
                order = IndependentCallMoveOrder(count);
                for (int index = 0; index < order.Length; index++)
                {
                    order[index] = present[order[index]];
                }

                SortOutgoingStackLoads(body, order, originalSlots: ReadStackOrderBeforeSend(body, start - 1));
            }

            WriteMoves(start, end, order);
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();

        bool WriteCarriedCons(int start, int end, int arity)
        {
            // A constructor fed by a tuple in X0 can reuse that dying register.
            // A second independent cons is built before argument placement, so
            // the first value participates in setup_args as an X-to-X copy.
            int retained = start - 2;
            if (retained < 1 || body[retained].Offset < copied
                || body[retained - 1] is not { Definition.Opcode: PutTuple, Operands: [var tuple, ..] }
                || !IsBareX0(tuple)
                || body[retained] is not
                {
                    Definition.Opcode: PutList,
                    Operands: [var head, { Kind: BeamOperandParameters.Y, TypeIndex: null } tail,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } temporary]
                }
                || head != tuple || temporary.Value.IsZero || temporary.Value >= arity
                || body[retained + 1] is not
                {
                    Definition.Opcode: PutList,
                    Operands: [var key, { Kind: BeamOperandParameters.Y, TypeIndex: null },
                    { Kind: BeamOperandParameters.X, TypeIndex: null } second]
                }
                || !IsNonRegisterValue(key) || second.Value.IsZero || second.Value >= arity || temporary == second)
            {
                return false;
            }

            var destinations = new SortedDictionary<int, int> { [(int)temporary.Value] = retained };
            for (int index = start; index < end; index++)
            {
                if (body[index].Operands is not [var value, { Kind: BeamOperandParameters.X, TypeIndex: null } destination]
                    || value.TypeIndex is not null || destination == second || destination.Value >= arity
                    || !destinations.TryAdd((int)destination.Value, index)
                    || (destination.Value.IsZero ? !IsNonRegisterValue(value) : value.Kind != BeamOperandParameters.Y))
                {
                    return false;
                }
            }

            var byDestination = destinations.Values.ToArray();
            var order = IndependentCallMoveOrder(byDestination.Length).Select(i => byDestination[i]).ToArray();
            SortOutgoingStackLoads(body, order);
            output.Write(code.Span[copied..body[retained].Offset]);
            output.WriteByte(PutList);
            WriteRegister(output, head);
            WriteRegister(output, tail);
            WriteRegister(output, tuple);
            output.Write(code.Span[body[retained + 1].Offset..body[start].Offset]);
            foreach (int index in order)
            {
                if (index == retained)
                {
                    output.WriteByte(Move);
                    WriteRegister(output, tuple);
                    WriteRegister(output, temporary);
                }
                else
                {
                    output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
                }
            }

            copied = body[end].Offset;

            return true;
        }

        bool WriteSavedProjectionInputs(int start, int end, int arity)
        {
            // The projection already defines one argument. Recover an
            // incoming X alias only through consecutive saves to Y. A call,
            // branch or intervening write ends the proof.
            if (start < 2 || body[start - 1] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [_, _, { Kind: BeamOperandParameters.X, TypeIndex: null } projected]
                } || projected.Value >= arity)
            {
                return false;
            }

            int load = body[start].Operands[0].Kind == BeamOperandParameters.Y ? start : start + 1;
            int literal = load == start ? start + 1 : start;
            if (body[load].Operands is not [{ Kind: BeamOperandParameters.Y, TypeIndex: null } slot, { TypeIndex: null } outgoing]
                || body[literal].Operands is not [{ TypeIndex: null } constant, { TypeIndex: null } input]
                || !IsNonRegisterValue(constant) || input.Value >= arity || outgoing.Value >= arity
                || input == outgoing || projected == input || projected == outgoing)
            {
                return false;
            }

            for (int save = start - 2; save >= 0; save--)
            {
                if (body[save] is not
                    {
                        Definition.Opcode: Move,
                        Operands: [
                        { Kind: BeamOperandParameters.X, TypeIndex: null } source,
                        { Kind: BeamOperandParameters.Y, TypeIndex: null } target]
                    })
                {
                    return false;
                }

                if (target != slot)
                {
                    continue;
                }

                if (source != input)
                {
                    return false;
                }

                output.Write(code.Span[copied..body[start].Offset]);
                output.WriteByte(Move);
                WriteRegister(output, input);
                WriteRegister(output, outgoing);
                output.Write(code.Span[body[literal].Offset..body[literal + 1].Offset]);
                copied = body[end].Offset;

                return true;
            }

            return false;
        }

        bool WriteProjectedCopies(int start, int end, int arity)
        {
            if (start < 2 || body[start - 2] is not
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } source,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } scratch
                    ]
                }
                || body[start - 1] is not
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null } tuple,
                        _,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } field
                    ]
                }
                || source == tuple || source.Value >= arity || tuple.Value >= arity || scratch.Value < arity
                || body[start].Operands is not [var fieldInput, var fieldOutput]
                || fieldInput != field || fieldOutput != source
                || body[start + 1].Operands is not [var savedInput, var savedOutput]
                || savedInput != scratch || savedOutput != tuple)
            {
                return false;
            }

            // The projection must read the original tuple before X is reused.
            // Its write to Y leaves the original argument in X until both copies.
            output.Write(code.Span[copied..body[start - 2].Offset]);
            output.Write(code.Span[body[start - 1].Offset..body[start].Offset]);
            output.WriteByte(Move);
            BeamCompactWriter.Write(output, XRegisterTag, source.Value);
            BeamCompactWriter.Write(output, XRegisterTag, tuple.Value);
            output.Write(code.Span[body[start].Offset..body[start + 1].Offset]);
            copied = body[end].Offset;

            return true;
        }

        void WriteMoves(int start, int end, int[] order)
        {
            if (order.SequenceEqual(Enumerable.Range(start, end - start)))
            {
                return;
            }

            output.Write(code.Span[copied..body[start].Offset]);
            foreach (int index in order)
            {
                output.Write(code.Span[body[index].Offset..body[index + 1].Offset]);
            }

            copied = body[end].Offset;
        }
    }

    private static int[]? ReadFinalIndependentCopies(IReadOnlyList<BeamInstruction> body, int end, int arity)
    {
        // Late scheduling can expose the entire argument vector after a
        // send, or all but the argument just built by put_tuple2.
        if (arity < 2 || end < arity)
        {
            return null;
        }

        int first = end - arity;
        bool saved = first > 0 && body[first - 1].Definition.Opcode == Send;
        int ready = -1;
        if (!saved)
        {
            if (arity < 3 || body[first] is not
                { Definition.Opcode: PutTuple, Operands: [{ Kind: BeamOperandParameters.X } tuple, ..] }
                || tuple.Value >= arity)
            {
                return null;
            }

            ready = (int)tuple.Value;
            first++;
        }

        var destinations = new SortedDictionary<int, int>();
        for (int index = first; index < end; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move,
                    Operands: [{ TypeIndex: null } source, { Kind: BeamOperandParameters.X, TypeIndex: null } target]
                }
                || target.Value >= arity || target.Value == ready
                || !destinations.TryAdd((int)target.Value, index))
            {
                return null;
            }

            // A send invalidates X. For a built tuple, restrict every
            // source to the suffix beyond the whole outgoing X prefix.
            if (saved ? source.Kind != BeamOperandParameters.Y
                : source.Kind != BeamOperandParameters.X || source.Value < arity)
            {
                return null;
            }
        }

        var byArgument = destinations.Values.ToArray();
        var order = IndependentCallMoveOrder(byArgument.Length).Select(index => byArgument[index]).ToArray();
        if (saved)
        {
            SortOutgoingStackLoads(body, order, originalSlots: ReadStackOrderBeforeSend(body, first - 1));
        }

        return order;
    }

    private static int[]? ReadForwardedResultOrder(IReadOnlyList<BeamInstruction> body, int end, int arity)
    {
        // setup_args omits X0 when a returning call supplies it. Recover
        // the other assignments before beam_trim relocates any Y slots.
        int count = arity - 1;
        int first = end - count;
        if (count < 2 || first < 1 || body[first - 1].Definition.Opcode is not (LocalCall or ExternalCall))
        {
            return null;
        }

        var byArgument = new int[arity];
        bool stack = false;
        bool literal = false;
        for (int index = first; index < end; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move,
                    Operands: [{ TypeIndex: null } source, { Kind: BeamOperandParameters.X, TypeIndex: null } target]
                }
                || target.Value <= 0 || target.Value >= arity || byArgument[(int)target.Value] != 0)
            {
                return null;
            }

            if (source.Kind == BeamOperandParameters.Y)
            {
                stack = true;
            }
            else if (IsNonRegisterValue(source))
            {
                literal = true;
            }
            else
            {
                return null;
            }

            byArgument[(int)target.Value] = index;
        }

        if (!stack || !literal)
        {
            return null;
        }

        // Without X dependencies each move is a separate chain. There
        // is no final X0 assignment to exempt from beam_block:sort_moves.
        int[] order = IndependentCallMoveOrder(count);
        for (int index = 0; index < order.Length; index++)
        {
            order[index] = byArgument[order[index] + 1];
        }

        SortOutgoingStackLoads(body, order, preserveReceiver: false);

        return order;
    }

    private static bool IsCompleteStackSetup(IReadOnlyList<BeamInstruction> body, int first, int end)
    {
        var destinations = new HashSet<int>();
        var loads = new HashSet<int>();
        for (int index = first; index < end; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } source,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } target]
                }
                || target.Value >= end - first || !destinations.Add((int)target.Value)
                || !loads.Add((int)source.Value))
            {
                return false;
            }
        }

        return IsBareX0(body[end - 1].Operands[1]);
    }

    private static bool HasSingleStackInput(IReadOnlyList<BeamInstruction> body, int start, int end)
    {
        bool found = false;
        for (int index = start; index < end; index++)
        {
            var source = body[index].Operands[0];
            if (IsNonRegisterValue(source))
            {
                continue;
            }

            if (found || source.Kind != BeamOperandParameters.Y)
            {
                return false;
            }

            found = true;
        }

        return found;
    }

    // A projection, constructor or incoming argument has already supplied
    // part of the call. Only reschedule the remaining simultaneous copies.
    // A move reading an earlier destination is sequential, not a copy of
    // the value at block entry. A repeated source can also cross a chain.
    private static int[]? ReadPartialCallCopies(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end,
        int arity,
        bool includeStack = false
    )
    {
        var moves = new List<(int Destination, int? Source, int Tag, int Value)>();
        var written = new HashSet<int>();
        var read = new HashSet<int>();
        for (int index = start; index < end; index++)
        {
            var source = body[index].Operands[0];
            var destination = body[index].Operands[1];
            if (destination.TypeIndex is not null || destination.Value >= arity
                || source.TypeIndex is not null || !written.Add((int)destination.Value))
            {
                return null;
            }

            int? register = null;
            if (source.Kind == BeamOperandParameters.X)
            {
                int input = (int)source.Value;
                if (written.Contains(input) || !read.Add(input))
                {
                    return null;
                }

                register = input;
            }
            else if (!(includeStack && source.Kind == BeamOperandParameters.Y)
                && source.Kind is not (BeamOperandParameters.LiteralValue or BeamOperandParameters.Integer
                or BeamOperandParameters.Atom or BeamOperandParameters.Nil))
            {
                return null;
            }

            moves.Add(((int)destination.Value, register, XRegisterTag, index));
        }

        if (read.Count == moves.Count)
        {
            return null;
        }

        moves.Sort((left, right) => left.Destination.CompareTo(right.Destination));
        var chains = CollectMoveChains(moves);
        chains.Reverse();

        return chains.SelectMany(chain => chain).Select(copy => copy.Value).ToArray();
    }

    private static bool TryReadForwardedLiteralOrder(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end,
        int arity,
        out int[] order
    )
    {
        order = [];
        var moves = new int[end - start];
        Array.Fill(moves, -1);
        for (int index = start; index < end; index++)
        {
            var source = body[index].Operands[0];
            if (source.TypeIndex is not null
                || source.Kind is not (BeamOperandParameters.LiteralValue or BeamOperandParameters.Integer
                    or BeamOperandParameters.Atom or BeamOperandParameters.Nil))
            {
                return false;
            }

            int slot = (int)body[index].Operands[1].Value - (arity - moves.Length);
            if (slot < 0 || slot >= moves.Length || moves[slot] >= 0)
            {
                return false;
            }

            moves[slot] = index;
        }

        // The unchanged incoming arguments contribute no moves to OTP's call setup.
        // Apply that same chain order only to the appended independent literals.
        order = IndependentCallMoveOrder(moves.Length);
        for (int index = 0; index < order.Length; index++)
        {
            order[index] = moves[order[index]];
        }

        return true;
    }

    private static int[]? ReadSavedCallResultArguments(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int end,
        int call,
        out BeamOperand? receiver
    )
    {
        receiver = null;
        var result = new BeamOperand(BeamOperandParameters.X, 0);
        if (start < 2 || body[start - 2].Definition.Opcode is not (LocalCall or ExternalCall)
            || body[call].Definition.Opcode is not (LocalCall or ExternalCall)
            || body[start - 1] is not
            {
                Definition.Opcode: Move,
                Operands: [var returned, { Kind: BeamOperandParameters.Y, TypeIndex: null } saved]
            }
            || returned != result)
        {
            return null;
        }

        var literals = new SortedDictionary<int, int>();
        BeamOperand? first = null;
        bool copiedResult = false;
        for (int index = start; index < end; index++)
        {
            var (source, destination) = (body[index].Operands[0], body[index].Operands[1]);
            if (destination == result)
            {
                if (first is not null || source is not { Kind: BeamOperandParameters.Y, TypeIndex: null })
                {
                    return null;
                }

                first = source;
            }
            else
            {
                // X1 can hold the deferred receiver. The saved call result
                // can feed a higher argument until the receiver overwrites X0.
                bool resultArgument = source == result && !copiedResult && first is null && destination.Value > 1;
                if (destination.TypeIndex is not null || destination.Value >= end - start
                    || !IsNonRegisterValue(source) && !resultArgument || !literals.TryAdd((int)destination.Value, index))
                {
                    return null;
                }

                copiedResult |= resultArgument;
            }
        }

        if (first is null)
        {
            return null;
        }

        // prefer_xregs keeps the saved result in X0. copy_retval puts an
        // independent first argument in X1 while X0 is reserved. In either
        // case order_moves leaves the assignment to X1 until the end.
        if (first != saved)
        {
            receiver = first;
        }

        return IndependentCallMoveOrder(end - start - 1)
            .Select(index => literals[index + 1]).ToArray();
    }

    private static int? FindOutgoingResultSave(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int restore,
        int arity
    )
    {
        if (body[restore].Operands is not
            [
            { Kind: BeamOperandParameters.X, TypeIndex: null, Value: var scratch },
            { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: true }
            ] || scratch.IsZero || scratch < arity)
        {
            return null;
        }

        // Ordinary calls only consume X0 through X(arity-1). No move between
        // the save and the final restore can read or overwrite either register.
        for (int index = restore - 1; index >= start; index--)
        {
            BeamOperand source = body[index].Operands[0];
            BeamOperand destination = body[index].Operands[1];
            if (source.Kind == BeamOperandParameters.X && (source.Value.IsZero || source.Value == scratch)
                || destination.Value.IsZero || destination.Value == scratch)
            {
                return source is { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: true }
                    && destination.TypeIndex is null && destination.Value == scratch ? index : null;
            }
        }

        return null;
    }

    private static int[]? ReadClearedCallResultArgumentOrder(IReadOnlyList<BeamInstruction> body, int end, int arity)
    {
        int start = end - arity - 1;
        if (arity != 3 || start < 1 || body[start - 1].Definition.Opcode is not (LocalCall or ExternalCall)
            || body[start] is not
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null },
                { Kind: BeamOperandParameters.X, Value: var destination, TypeIndex: null }
                ]
            } || destination != 2
            || body[start + 1] is not
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.Y, TypeIndex: null } receiver,
                { Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null }
                ]
            }
            || body[start + 2] is not
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.Y, TypeIndex: null } independent,
                { Kind: BeamOperandParameters.X, Value.IsOne: true, TypeIndex: null }
                ]
            } || independent == receiver
            || body[end - 1] is not
            {
                Definition.Opcode: InitYRegisters,
                Operands: [_, var firstClear, var secondClear]
            } || !(firstClear == receiver && secondClear == independent
                || firstClear == independent && secondClear == receiver))
        {
            return null;
        }

        // beam_ssa_codegen:order_moves emits the independent component
        // before preserving the previous call's X0 and then replacing it.
        // The two cleared Y sources still have their original last reads.
        int[] byDestination = [start + 1, start + 2, start];

        return IndependentCallMoveOrder(arity).Select(destination => byDestination[destination]).ToArray();
    }

    private static int[]? ReadSplitStackArgumentOrder(
        IReadOnlyList<BeamInstruction> body,
        int end,
        int arity,
        bool ascendingDestinations = false
    )
    {
        int start = end - arity - 1;
        if (arity < 3 || start < 0
            || body[end - 2].Definition.Opcode != InitYRegisters
            || body[end - 1] is not
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.Y, TypeIndex: null } receiver,
                { Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null }
                ]
            } || body[end - 2].Operands.Skip(1).Any(slot => SameProjectionRegister(slot, receiver)))
        {
            return null;
        }

        if (start > 0 && body[start - 1] is
            {
                Definition.Opcode: Move,
                Operands: [{ Kind: BeamOperandParameters.Y }, { Kind: BeamOperandParameters.X, Value.Sign: > 0 }]
            })
        {
            return null;
        }

        var sources = new HashSet<int>();
        int[] scheduled = ascendingDestinations ? Enumerable.Range(1, arity - 1).ToArray() : IndependentCallMoveOrder(arity);
        for (int index = start; index < end - 2; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } source,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } destination
                    ]
                } || destination.Value != scheduled[index - start]
                || !sources.Add((int)source.Value))
            {
                return null;
            }
        }

        // beam_block sorts the adjacent loads by Y. The kill and following X0
        // move are outside this block and keep their original positions.
        return Enumerable.Range(start, arity - 1).OrderBy(index => body[index].Operands[0].Value).ToArray();
    }

    private static bool IsIndependentArithmeticResultSetup(IReadOnlyList<BeamInstruction> body, int end)
    {
        // The BIF has already supplied one argument. The two remaining
        // moves are independent, and beam_ssa_codegen:order_moves
        // leaves the X0 move next to the located call.
        return body[end - 3] is
        {
            Definition.Opcode: GcBifTwo,
            Operands: [{ Value.IsZero: true }, _, _, _, _, { Kind: BeamOperandParameters.X } produced]
        }
            && produced.Value > 0 && produced.Value < 3
            && body[end - 2] is
            {
                Definition.Opcode: Move,
                Operands: [
                { Kind: BeamOperandParameters.Y, TypeIndex: null },
                { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: true }
                ]
            }
            && body[end - 1] is
            {
                Definition.Opcode: Move,
                Operands: [var constant, { Kind: BeamOperandParameters.X, TypeIndex: null } outgoing]
            }
            && outgoing.Value == 3 - produced.Value && IsNonRegisterValue(constant) && constant.TypeIndex is null;
    }

    internal static int[] StackSlotsBeforeTrim(
        int removed,
        int remaining,
        IReadOnlyList<(int Source, int Destination)> relocations
    )
    {
        var original = Enumerable.Range(0, removed + remaining).ToArray();
        foreach (var (source, destination) in relocations)
        {
            original[destination] = original[source];
        }

        return original[removed..];
    }

    // beam_block orders the stack reads before beam_trim moves live values.
    // A discarded send can separate several such relocations from the tail.
    private static int[]? ReadStackOrderBeforeSend(IReadOnlyList<BeamInstruction> body, int producer)
    {
        if (producer < 0 || body[producer].Definition.Opcode != Send)
        {
            return null;
        }

        int[]? slots = null;
        for (int i = producer - 1; i >= 0; i--)
        {
            if (body[i].Definition.Opcode is Line or TestHeap or BifZero or PutTuple or LocalCall or ExternalCall or Move)
            {
                continue;
            }
            if (body[i] is not { Definition.Opcode: TrimFrame, Operands: [var removed, var remaining] }
                || remaining.Value <= 0 || removed.Value <= 0 || remaining.Value + removed.Value > BeamOperandParameters.MaximumRegister)
            {
                break;
            }

            var prior = ReadStackOrderBeforeCall(body, i + 1)
                ?? Enumerable.Range((int)removed.Value, (int)remaining.Value).ToArray();
            if (slots is null)
            {
                slots = prior;
            }
            else
            {
                if (slots.Any(slot => slot >= prior.Length))
                {
                    return null;
                }

                slots = slots.Select(slot => prior[slot]).ToArray();
            }
        }

        return slots;
    }

    private static int[]? ReadStackOrderBeforeCall(IReadOnlyList<BeamInstruction> body, int producer)
    {
        // beam_block sorted the argument loads before beam_trim compacted
        // the frame. Replay the immediately preceding relocations as a map
        // to the original Y numbers. Only order keys change, never operands.
        int trim = producer - 1;
        while (trim >= 0 && body[trim].Definition.Opcode == Line)
        {
            trim--;
        }

        if (trim < 1 || body[trim] is not
            { Definition.Opcode: TrimFrame, Operands: [var removed, var remaining] }
            || removed.Value <= 0 || remaining.Value <= 0
            || removed.Value + remaining.Value > BeamOperandParameters.MaximumRegister)
        {
            return null;
        }

        var relocations = new List<(int Source, int Destination)>();
        for (int index = trim - 1; index >= 0; index--)
        {
            if (body[index] is not
                {
                    Definition.Opcode: Move,
                    Operands: [
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } from,
                    { Kind: BeamOperandParameters.Y, TypeIndex: null } to]
                })
            {
                break;
            }

            if (from.Value >= removed.Value + remaining.Value || to.Value >= removed.Value + remaining.Value)
            {
                return null;
            }

            relocations.Add(((int)from.Value, (int)to.Value));
        }

        if (relocations.Count == 0)
        {
            return null;
        }

        relocations.Reverse();

        return StackSlotsBeforeTrim((int)removed.Value, (int)remaining.Value, relocations);
    }

    private static void SortOutgoingStackLoads(
        IReadOnlyList<BeamInstruction> body,
        int[] order,
        bool preserveReceiver = true,
        int[]? originalSlots = null
    )
    {
        // OTP beam_block sorts contiguous Y-to-X loads before the final X0 move.
        int limit = preserveReceiver ? order.Length - 1 : order.Length;
        for (int first = 0; first < limit;)
        {
            int last = first;
            while (last < limit && body[order[last]].Operands[0] is
                { Kind: BeamOperandParameters.Y, TypeIndex: null })
            {
                last++;
            }

            if (last - first > 1)
            {
                int[] sorted = order[first..last].Reverse()
                    .OrderBy(index =>
                    {
                        int slot = (int)body[index].Operands[0].Value;

                        return originalSlots is not null && slot < originalSlots.Length ? originalSlots[slot] : slot;
                    })
                    .ToArray();
                sorted.CopyTo(order, first);
            }

            first = Math.Max(last, first + 1);
        }
    }

    private static bool CallConsumesFreshClosure(IReadOnlyList<BeamInstruction> body, int call)
    {
        if (body[call] is not { Definition.Opcode: LocalCall or ExternalCall, Operands: [{ Value.IsOne: true }, _] })
        {
            return false;
        }

        int producer = call - 1;
        while (producer >= 0 && body[producer].Definition.Opcode == Line)
        {
            producer--;
        }

        return producer >= 0 && body[producer] is
        {
            Definition.Opcode: MakeFun,
            Operands: [_, { Kind: BeamOperandParameters.X, Value.IsZero: true }, { Value.IsZero: true }]
        };
    }

    private static int[]? ReadCallResultArgumentMoveOrder(
        IReadOnlyList<BeamInstruction> body,
        int start,
        int call,
        int arity,
        int discardedSlots = 0
    )
    {
        bool framedTail = body[call].Definition.Opcode is TailLocalCallWithFrame or TailExternalCallWithFrame;
        if (start == 0 || body[start - 1].Definition.Opcode is not (LocalCall or ExternalCall)
            || !framedTail && body[call].Definition.Opcode is not (LocalCall or ExternalCall)
            || framedTail && discardedSlots != 0)
        {
            return null;
        }

        // The pre-trim form starts with the result copy, followed only by loads
        // from the caller's frame. All outgoing X registers are written once.
        if (discardedSlots > 0 && body[start].Operands is not
            [{ Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null }, _])
        {
            return null;
        }

        // A call consuming a freshly constructed zero-environment closure
        // leaves its result in X0. Other outgoing arguments can use the frame.
        bool closureInput = framedTail && CallConsumesFreshClosure(body, start - 1);
        // A direct call kills the previous X registers. When all inputs
        // except its single result come from Y, every reload is independent
        // of the result until X0 itself is assigned. Repeated Y reads are safe.
        bool stackInputs = framedTail;
        for (int index = start; stackInputs && index < start + arity; index++)
        {
            var source = body[index].Operands[0];
            stackInputs = IsBareX0(source) || source is { Kind: BeamOperandParameters.Y, TypeIndex: null };
        }


        var byDestination = new int[arity];
        Array.Fill(byDestination, -1);
        bool copiedResult = false;
        for (int index = start; index < start + arity; index++)
        {
            BeamOperand source = body[index].Operands[0];
            BeamOperand destination = body[index].Operands[1];
            if (destination.Value >= arity || byDestination[(int)destination.Value] >= 0
                || (discardedSlots > 0 || framedTail) && destination.TypeIndex is not null)
            {
                return null;
            }

            if (source is { Kind: BeamOperandParameters.X, Value.IsZero: true, TypeIndex: null })
            {
                if (copiedResult || destination.Value.IsZero || byDestination[0] >= 0)
                {
                    return null;
                }

                copiedResult = true;
            }
            else if (discardedSlots > 0)
            {
                if (source is not { Kind: BeamOperandParameters.Y, TypeIndex: null }
                    || source.Value >= discardedSlots)
                {
                    return null;
                }
            }
            else if (!IsNonRegisterValue(source)
                && !((destination.Value.IsZero || closureInput || stackInputs) && source is { Kind: BeamOperandParameters.Y, TypeIndex: null }))
            {
                return null;
            }

            byDestination[(int)destination.Value] = index;
        }

        if (!copiedResult || framedTail && body[byDestination[0]].Operands[0] is not
            { Kind: BeamOperandParameters.Y, TypeIndex: null })
        {
            return null;
        }

        // The ordered move chain leaves the replacement of X0 last, after its
        // only read. The remaining arguments have no dependencies on X.
        int[] order = IndependentCallMoveOrder(arity);
        for (int index = 0; index < order.Length; index++)
        {
            order[index] = byDestination[order[index]];
        }

        if (discardedSlots > 0 || stackInputs)
        {
            // At least two non-result, non-receiver arguments are
            // required for a contiguous group to change its order.
            var originalSlots = stackInputs && arity > 3 ? ReadStackOrderBeforeCall(body, start - 1) : null;
            SortOutgoingStackLoads(body, order, originalSlots: originalSlots);
        }

        return order;
    }

    private static int[]? ReadNestedTailCallMoveOrder(IReadOnlyList<BeamInstruction> body, int start, int call)
    {
        if (start == 0 || body[start - 1].Definition.Opcode is not (LocalCall or ExternalCall)
            || body[call].Definition.Opcode is not (TailLocalCallWithFrame or TailExternalCallWithFrame)
            || body[start].Operands is not
                [{ Kind: BeamOperandParameters.X, Value.IsZero: true }, { Kind: BeamOperandParameters.X, Value: var result }] || result != 2
            || body[start + 1].Operands is not
                [{ Kind: BeamOperandParameters.Atom or BeamOperandParameters.Integer or BeamOperandParameters.LiteralValue or BeamOperandParameters.Nil },
                { Kind: BeamOperandParameters.X, Value.IsZero: true }]
            || body[start + 2].Operands is not
                [{ Kind: BeamOperandParameters.Y }, { Kind: BeamOperandParameters.X, Value: var saved }] || saved != 1)
        {
            return null;
        }

        // OTP order_moves emits the separate Y load before the chain that reads and replaces X0.
        return [start + 2, start, start + 1];
    }

    private static bool CallFollowsFrameTrim(IReadOnlyList<BeamInstruction> body, int call)
    {
        int previous = call - 1;
        // A direct unary X0 pipeline preserves the same trimmed frame.
        while (call >= 0 && body[call] is { Definition.Opcode: LocalCall or ExternalCall, Operands: [{ Value.IsOne: true }, _] })
        {
            while (previous >= 0 && body[previous].Definition.Opcode == Line)
            {
                previous--;
            }

            if (previous < 0 || body[previous].Definition.Opcode is not (LocalCall or ExternalCall))
            {
                break;
            }

            call = previous;
            previous--;
        }

        while (previous >= 0 && body[previous].Definition.Opcode is (Line or Move or Swap))
        {
            previous--;
        }

        // OTP preserves argument preparation through a frame trim.
        return previous >= 0 && body[previous].Definition.Opcode == TrimFrame;
    }
}
