using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // Place the allocation at the last point before splitting the
    // list. The incoming list dies at get_list, so its register is
    // available for the tail. The head survives until the final move.
    private byte[]? CompactConsSendInputs(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !code.Span.Contains(Send)
            || !code.Span.Contains(GetList) || !code.Span.Contains(AllocateHeap)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        using var output = new MemoryStream();
        int copied = 0;
        for (int index = 0; index + 4 < body.Count; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: GetList, Operands: [
                    { Kind: BeamOperandParameters.X, TypeIndex: null, Value.IsZero: true } input,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } head,
                    { Kind: BeamOperandParameters.X, TypeIndex: null } tail]
                }
                || head.Value <= 1 || tail.Value != head.Value + 1
                || body[index + 1] is not
                {
                    Definition.Opcode: AllocateHeap,
                    Operands: [{ Value.IsZero: true }, { Kind: BeamOperandParameters.Unsigned } words, var live]
                }
                || live.Value != tail.Value + 1
                || body[index + 2] is not
                {
                    Definition.Opcode: PutTuple,
                    Operands: [{ Kind: BeamOperandParameters.X, Value.IsOne: true }, _, ..]
                } tuple
                || !IsMove(body[index + 3], head, input))
            {
                continue;
            }

            int send = index + 4;
            while (send < body.Count && body[send].Definition.Opcode == Line)
            {
                send++;
            }

            // No other input may depend on the old X0 or on a register
            // that the narrower allocation would discard.
            var fields = tuple.Operands.Skip(2).ToArray();
            if (send == body.Count || body[send].Definition.Opcode != Send
                || !fields.Contains(tail)
                || fields.Any(field => field.Kind != BeamOperandParameters.X || field.TypeIndex is not null
                    || field.Value.IsZero || field.Value > tail.Value))
            {
                continue;
            }

            output.Write(code.Span[copied..body[index].Offset]);
            output.WriteByte(AllocateHeap);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, 0);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, words.Value);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, head.Value);
            output.WriteByte(GetList);
            WriteRegister(output, input);
            WriteRegister(output, head);
            WriteRegister(output, input);
            output.WriteByte(PutTuple);
            WriteRegister(output, tuple.Operands[0]);
            output.WriteByte(ExtendedListOperand);
            BeamCompactWriter.Write(output, BeamWire.UnsignedTag, fields.Length);
            foreach (var field in fields)
            {
                WriteRegister(output, field == tail ? input : field);
            }

            copied = body[index + 3].Offset;
            index = send;
        }

        if (copied == 0)
        {
            return null;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    private sealed partial class GeneralEmitter
    {
        // Specialize only the nil branch at the head. The alternative
        // retains the tail as-is, including improper list tails.
        private bool TryEmitConstructedSendBranches(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable receiver, var empty],
                    Body: Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable first } shortSend
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable peer, Erlang.Pattern.Variable data],
                    Body: Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable second } longSend
                }
                ]
                || !IsEmptyListPattern(empty) || IsWildcard(receiver) || !DistinctBindings(peer, data)
                || first.Name != receiver.Name || second.Name != peer.Name
                || ReadPreparedRegisterSend(shortSend, new Dictionary<string, int> { [receiver.Name] = 0 }) is not { } shortPlan
                || ReadPreparedRegisterSend(longSend, new Dictionary<string, int> { [peer.Name] = 0, [data.Name] = 1 }) is not { } longPlan)
            {
                return false;
            }

            int other = Label();
            if (HasEmptyOrBinaryColumn(function, 1))
            {
                int nil = ProperListTypeBits & ~ConsTypeBits;
                owner.Op(IsNil, LabelTag, other);
                owner.EmitTypedRegister(1, nil | MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            }
            else
            {
                owner.EmitNilTest(XRegisterTag, 1, other);
            }

            Finish(shortPlan, shortSend);
            Mark(other);
            Finish(longPlan, longSend);

            return true;

            void Finish(CallArgumentConstructions plan, Expr.Binary send)
            {
                EmitPreparedRegisterSend(plan);
                var at = location;
                owner.EmitArithmeticLine(send.SourceLine, ref at);
                owner.instructions.WriteByte(Send);
                owner.EmitFrameReturn();
            }
        }

        private CallArgumentConstructions? ReadPreparedRegisterSend(Expr.Binary send, Dictionary<string, int> inputs, bool preserve = true) =>
            ReadCallArgumentConstructions(
                [send.Left, send.Right],
                result: -1,
                saved: new Dictionary<string, int>(),
                inputs: inputs,
                preserveX0: preserve,
                isSelf: IsReceiverSelf
            );

        private void EmitPreparedRegisterSend(CallArgumentConstructions plan)
        {
            EmitFrameAllocation(plan.Live, 0, plan.Constructions.Sum(construction => construction.HeapWords));
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
        }

        // Follow the selected field rather than joining unrelated fields
        // of the same record. An update of another field is a transparent
        // edge. The seed and every replacement must agree with the union.
        private bool HasEmptyOrBinaryColumn(FunctionDefinition entry, int argument)
        {
            if (!CanUseEntryTypeFacts() || owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            {
                return false;
            }

            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            var work = new Stack<(FunctionDefinition Target, int Slot, (string Name, int Arity, int Index)? Field)>();
            var visited = new HashSet<(string, int, int, (string, int, int)?)>();
            bool binary = false;
            bool nil = false;
            work.Push((entry, argument, null));
            while (work.TryPop(out var node))
            {
                var signature = (node.Target.Name, node.Target.Arity);
                if (!visited.Add((signature.Name, signature.Arity, node.Slot, node.Field)))
                {
                    continue;
                }

                if (owner.IsDeclaredNative(signature) || owner.exportedFunctions.Contains(signature)
                    || sites.Indirect.Contains(signature) || !sites.Direct.TryGetValue(signature, out var callers))
                {
                    return false;
                }

                foreach (var site in callers)
                {
                    if (site.InNestedScope || !Prove(site, site.Call.Arguments[node.Slot], node.Field))
                    {
                        return false;
                    }
                }
            }

            return binary && nil;

            bool Prove(AtomCallSites.Site site, Expr value, (string Name, int Arity, int Index)? field)
            {
                if (field is { } selected)
                {
                    if (selected.Index <= 0 || selected.Index >= selected.Arity)
                    {
                        return false;
                    }

                    if (value is Expr.RecordConstruction record)
                    {
                        value = RecordExpressions.Create(record);
                    }

                    if (value is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple)
                    {
                        return selected.Name == tag.Name && selected.Arity == tuple.Items.Count
                            && Prove(site, tuple.Items[selected.Index], null);
                    }

                    if (value is Expr.RecordUpdate update && update.Name == selected.Name && update.Arity == selected.Arity)
                    {
                        var replacements = update.Fields.Where(item => item.Index == selected.Index).ToArray();

                        return replacements.Length == 0 ? Prove(site, update.Value, field)
                            : replacements.Length == 1 && Prove(site, replacements[0].Value, null);
                    }
                }
                else if (value is Expr.RecordAccess access)
                {
                    return Prove(site, access.Value, (access.Name, access.Arity, access.Index));
                }
                else if (AttributeLiteral.TryNormalizeConstant(value, out Term literal))
                {
                    if (literal is Nil)
                    {
                        nil = true;

                        return true;
                    }

                    if (literal is BitString { IsBinary: true })
                    {
                        binary = true;

                        return true;
                    }

                    return false;
                }

                if (value is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                if (field is null && LocalFunctionEntries.Walk(site.Clause.Body).Count(expr => ReferenceEquals(expr, site.Call)) == 1
                    && (Guarded(site.Clause.Guard)
                    || LocalFunctionEntries.Walk(site.Clause.Body).OfType<Expr.Case>().Any(choice =>
                        choice.Clauses.Any(branch => Guarded(branch.Guard)
                            && LocalFunctionEntries.Walk(branch.Body).Any(expr => ReferenceEquals(expr, site.Call))))))
                {
                    binary = true;

                    return true;
                }

                for (int i = 0; i < site.Clause.Patterns.Count; i++)
                {
                    var pattern = site.Clause.Patterns[i];
                    if (pattern is Erlang.Pattern.Variable forwarded && forwarded.Name == variable.Name
                        || pattern is AliasPattern alias && TryReadPatternAlias(alias, out var bound, out _)
                            && bound.Name == variable.Name)
                    {
                        work.Push((site.Caller, i, field));

                        return true;
                    }
                }

                return false;

                bool Guarded(Expr? guard) => guard is not null && PredicateConjuncts(guard)
                    .Any(test => IsDirectStateBif(test, AutoImportNames.IsBinary, variable.Name));
            }
        }

        private bool TryEmitSelfSendContinuation(Clause clause)
        {
            if (clause.Body is not Expr.Sequence
                {
                    Items: [Expr.Binary { Operator: ErlangOperators.Send, Right: Expr.Tuple } send, var continuation]
                })
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int width = parameters.Length;
            if (width == 0 && send.Left is Expr.Call { Arguments: [], DynamicRemote: false } destination
                && (TryResolveOrdinaryCallTarget(destination, out _)
                    || destination.Function == AutoImportNames.GroupLeader && owner.ResolvesErlangBif(destination))
                && continuation is Expr.Receive
                {
                    Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                            }], Body: Expr.Variable result
                        }],
                    Timeout: Expr.Literal { Value: Integer delay }, After: { } expired
                }
                && delay.Value >= 0 && !IsWildcard(field) && field.Name == result.Name
                && TryFoldSourceConstant(expired, out Term fallback)
                && ReadCallArgumentConstructions(
                    [send.Left, send.Right],
                    result: 0,
                    saved: new Dictionary<string, int>(),
                    inputs: new Dictionary<string, int>(),
                    preserveX0: true,
                    isSelf: IsReceiverSelf
                ) is { SelfRegister: not null } request)
            {
                // The destination is the sole live root at test_heap. The
                // receive loop starts after send and needs no incoming slot.
                EmitFrameAllocation(0, 0);
                var previous = location;
                if (destination.Function == AutoImportNames.GroupLeader && owner.ResolvesErlangBif(destination))
                {
                    Call(destination.Module, destination.Function, 0);
                }
                else
                {
                    previous = EmitBranchCall(destination, location);
                }

                EmitCallArgumentConstructions(request, 0);
                EmitMessageSource(send, previous);
                int scan = Label();
                int skip = Label();
                int wait = Label();
                Mark(scan);
                owner.Op(LoopReceive, LabelTag, wait);
                owner.Operand(XRegisterTag, 0);
                owner.EmitRecordTest(
                    skip,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitFrameReturn();
                Mark(skip);
                owner.Op(LoopReceiveEnd, LabelTag, scan);
                Mark(wait);
                if (!delay.Value.IsZero)
                {
                    owner.Op(WaitTimeout, LabelTag, scan);
                    owner.LiteralOperand(delay);
                }

                owner.instructions.WriteByte(ReceiveTimeout);
                owner.EmitConstant(fallback, 0);
                owner.EmitFrameReturn();

                return true;
            }

            if (width == 0 || !DistinctBindings(parameters) || send.Left is not Expr.Variable receiver
                || continuation is not Expr.Call tail || !HasOrdinaryClosedTryTarget(tail))
            {
                return false;
            }

            var names = parameters.Select(p => p.Name).ToArray();
            int recipient = Array.IndexOf(names, receiver.Name);
            if (recipient < 0 || ReadEntryCall(tail, [], names.Reverse().ToArray()) is not { SavedInputs: { } loads } resume
                || loads.Select(load => load.Source).Distinct().Count() != width)
            {
                return false;
            }

            // Inputs needed by the tail call survive send in reversed Y
            // order. Until send, the original X values remain available.
            var inputs = names.Select((name, index) => (name, index))
                .ToDictionary(item => item.name, item => item.index, StringComparer.Ordinal);
            inputs.Remove(receiver.Name);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [receiver.Name] = width - recipient - 1 };
            if (ReadCallArgumentConstructions(
                [send.Left, send.Right],
                result: -1,
                saved: saved,
                inputs: inputs,
                isSelf: IsReceiverSelf
            ) is not { SelfRegister: not null } message)
            {
                return false;
            }

            EmitFrameAllocation(width, width, message.Constructions.Sum(item => item.HeapWords));
            for (int slot = 0; slot < width; slot++)
            {
                SaveOutgoingX(width - slot - 1, slot);
            }

            EmitCallArgumentConstructions(message, -1, heapChecked: true);
            EmitMessageSource(send, location);
            owner.EmitOrderedTailMoves(resume.Moves, resume.Constants, loads);
            EmitTerminalCallTail(
                tail,
                null,
                true,
                width
            );

            return true;
        }

        private bool TryEmitEntryRegisterSend(Clause clause)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            if (TryEmitSelfSendContinuation(clause))
            {
                return true;
            }

            Expr operation = clause.Body;
            Term? returnValue = null;
            EntryCall? afterSend = null;
            if (operation is Expr.Sequence { Items: [var first, var continuation] })
            {
                if (AttributeLiteral.TryNormalizeConstant(continuation, out Term constant))
                {
                    returnValue = constant;
                }
                else if (continuation is Expr.Call call && ReadEntryCall(call, []) is { } terminal)
                {
                    // No incoming value may be required after the send
                    // clobbers the argument registers.
                    afterSend = terminal;
                }
                else
                {
                    return false;
                }

                operation = first;
            }

            if (operation is not Expr.Binary { Operator: ErlangOperators.Send } send
                || send.Left is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(send.Left, out _))
            {
                return false;
            }

            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                var input = (Pattern.Variable)clause.Patterns[index];
                if (input.Name != VariableScopeNames.Wildcard)
                {
                    inputs.Add(input.Name, index);
                }
            }

            const int messageRegister = 1;
            bool inPlace = send.Left is Expr.Variable destination && inputs.TryGetValue(destination.Name, out int original)
                && original == 0;
            if (inPlace && AttributeLiteral.TryNormalizeConstant(send.Right, out Term message))
            {
                EmitFrameAllocation(1, 0);
                owner.EmitConstant(message, messageRegister);
            }
            else if (inPlace && send.Right is Expr.Variable payload && inputs.TryGetValue(payload.Name, out int source))
            {
                EmitFrameAllocation(source + 1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    source,
                    XRegisterTag,
                    messageRegister
                );
            }
            else if (ReadPreparedRegisterSend(send, inputs, inPlace) is { } plan)
            {
                EmitPreparedRegisterSend(plan);
            }
            else
            {
                return false;
            }

            // Send consumes the original recipient and returns the message in X0.
            var previous = location;
            owner.EmitArithmeticLine(send.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
            if (afterSend is not null)
            {
                EmitEntryCallArguments(afterSend);
                EmitPreparedFrameTail(afterSend, previous, 0);

                return true;
            }

            if (returnValue is not null)
            {
                owner.EmitConstant(returnValue, 0);
            }

            owner.EmitFrameReturn();

            return true;
        }
    }
}
