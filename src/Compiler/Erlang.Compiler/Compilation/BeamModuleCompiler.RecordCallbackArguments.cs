using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private const string MemoryQueryFunction = "memory";

        private bool TryEmitDynamicCallbackEntries(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitTaggedStateRequest(function)
                || TryEmitForwardedApplyCleanup(function)
                || TryEmitCaughtApplyEffect(function)
                || TryEmitSelfReportSequence(function);
        }

        private bool TryEmitTaggedStateRequest(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom stop }, Pattern.Variable ignored, Pattern.Variable original],
                    Body: var stopBody
                },
                {
                    Guard: null, Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom operation }, Pattern.Variable value] },
                        Pattern.Variable unused, Pattern.Variable record],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal marker, Expr.Literal status, Expr.RecordUpdate
                        {
                            Value: Expr.Variable input, Fields: [{ Index: var field, Value: Expr.Variable replacement }]
                        } update]
                    } reply
                },
                {
                    Guard: null, Patterns: [Pattern.Variable request, Pattern.Variable sender, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [var format, Expr.List { Tail: null, Items: var items }]
                        } report, Expr.Tuple result]
                    }
                }]
                || !DistinctBindings(ignored, original) || !DistinctBindings(value, unused, record)
                || !DistinctBindings(request, sender, state)
                || replacement.Name != value.Name || input.Name != record.Name
                || !TryResolveOrdinaryCallTarget(report, out _) || !TryFoldSourceConstant(format, out Term message)
                || !MatchesVariables(items, sender, request)
                || ReadCallArgumentConstructions(
                    [result],
                    -1,
                    new Dictionary<string, int> { [state.Name] = 0, [request.Name] = 1 },
                    inputs: new Dictionary<string, int>()
                ) is not { Moves.Count: 0 } final)
            {
                return false;
            }

            Expr.Call? action = null;
            if (stopBody is Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Call call }, Expr.Tuple tuple]
                }
                && DistinctBindings(saved, ignored, original) && MatchesVariables(call.Arguments, original)
                && TryResolveOrdinaryCallTarget(call, out _)
                && tuple.Items is [Expr.Literal, Expr.Literal, Expr.Variable answer, Expr.Variable kept]
                && answer.Name == saved.Name && kept.Name == original.Name)
            {
                action = call;
                stopBody = tuple;
            }
            else if (stopBody is not Expr.Tuple { Items: [Expr.Literal, Expr.Literal, Expr.Literal, Expr.Variable source] }
                || source.Name != original.Name)
            {
                return false;
            }

            var response = (Expr.Tuple)stopBody;
            int atom = Label();
            int other = Label();
            int bad = Label();
            EmitCheckedPairSelector(operation, atom, other);
            EmitDetailRecordTest(
                2,
                update.Arity,
                Term.A(update.Name),
                bad
            );
            EmitOwnedRecordHeap(update.Arity + 1 + reply.Items.Count + 1, function.Arity);
            owner.EmitTuplePart(0, 1, 0);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                2,
                0,
                [(field, XRegisterTag, 0, null)]
            );
            owner.EmitTupleHeader(XRegisterTag, reply.Items.Count, 0);
            owner.LiteralOperand(marker.Value);
            owner.LiteralOperand(status.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            Mark(atom);
            EmitConfigurationAtomTest(stop, other);
            if (action is not null)
            {
                EmitFrameAllocation(function.Arity, 1);
                SaveOutgoingX(2, 0);
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(action, location);
            }

            EmitOwnedRecordHeap(response.Items.Count + 1, action is null ? function.Arity : 1);
            owner.EmitTupleHeader(XRegisterTag, response.Items.Count, 0);
            foreach (Expr.Literal constant in response.Items.OfType<Expr.Literal>())
            {
                owner.LiteralOperand(constant.Value);
            }

            if (action is null)
            {
                owner.Operand(XRegisterTag, 2);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(other);
            EmitFrameAllocation(function.Arity, 2, items.Count * ConsHeapWords);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            owner.EmitConstant(message, 0);
            EmitBranchCall(report, location);
            EmitCallArgumentConstructions(final, -1);
            owner.EmitFrameReturn(2);

            Mark(bad);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(BadRecord, XRegisterTag, 2);

            return true;
        }

        private bool TryEmitForwardedApplyCleanup(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Call
                        {
                            Arguments: [Expr.Variable module, Expr.Literal { Value: Atom method },
                                        Expr.List { Tail: null, Items: var arguments }]
                        } invoke,
                                Expr.Call { Arguments: [Expr.Variable retained] } cleanup,
                                Expr.Call { Arguments: [Expr.Literal reason] } tail]
                    }
                } row]
                || !HasUnconditionalParameters(row) || !IsExpandedApply(invoke)
                || !TryResolveOrdinaryCallTarget(cleanup, out _)
                    && !(cleanup.Function == AutoImportNames.Unlink && owner.ResolvesErlangBif(cleanup))
                || !TryResolveOrdinaryCallTarget(tail, out _, allowControlTransfer: true))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Pattern.Variable>().ToArray();
            int saved = Array.FindIndex(parameters, parameter => parameter.Name == retained.Name);
            if (saved < 0 || !DistinctBindings(parameters) || module.Name != parameters[0].Name
                || !MatchesVariables(arguments, parameters[1..]))
            {
                return false;
            }

            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(saved, 0);
            var moves = Enumerable.Range(0, arguments.Count).Select(index => (index, index + 1)).ToList();
            moves.Add((arguments.Count, 0));
            owner.EmitOrderedTailMoves(moves, [(function.Arity, method)]);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, arguments.Count);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            var at = EmitBranchCall(cleanup, CallLocation(invoke, location));
            owner.EmitConstant(reason.Value, 0);
            EmitBranchTail(tail, 0, at);

            return true;
        }

        private bool TryEmitCaughtApplyEffect(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.Arity + 1 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [Expr.Variable module, Expr.Literal { Value: Atom method },
                                        Expr.List { Tail: null, Items: var arguments }]
                            } invoke
                        },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom expected }],
                            Body: Expr.Literal success
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable caught],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Call
                                {
                                    Arguments: [var format, Expr.List { Tail: null, Items: [Expr.Variable value] }]
                                } report, Expr.Literal result]
                            }
                        }]
                    }
                } row]
                || !HasUnconditionalParameters(row) || !IsExpandedApply(invoke)
                || arguments is not [Expr.Variable first, Expr.Call self, ..] || !IsReceiverSelf(self)
                || !TryFoldSourceConstant(format, out Term message) || !TryResolveOrdinaryCallTarget(report, out _)
                || !success.Value.Equals(expected) || value.Name != caught.Name)
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. parameters, caught]) || module.Name != parameters[0].Name
                || first.Name != parameters[1].Name || !MatchesVariables(arguments.Skip(2).ToArray(), parameters[2..]))
            {
                return false;
            }

            int end = Label();
            int failed = Label();
            EmitFrameAllocation(function.Arity, 1);
            EmitReceiverSelf(function.Arity);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, end);
            owner.EmitOrderedTailMoves(
                [(0, 1), (1, function.Arity), (function.Arity, 0)],
                [(function.Arity + 1, method)]
            );
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, arguments.Count);
            Mark(end);
            owner.Op(CatchEnd, YRegisterTag, 0);
            EmitConfigurationAtomTest(expected, failed);
            owner.EmitFrameReturn(1);

            Mark(failed);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(message, 0);
            EmitBranchCall(report, CallLocation(invoke, location));
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitSelfReportSequence(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses.Count is < 1 or > 2
                || function.Clauses[^1] is not { Guard: null, Patterns: [Pattern.Variable reason, Pattern.Variable state] } standard
                || !DistinctBindings(reason, state)
                || ReadReport(
                    standard,
                    reason,
                    state,
                    null
                ) is not { } normal)
            {
                return false;
            }

            if (function.Clauses.Count == 2)
            {
                if (function.Clauses[0] is not
                    {
                        Guard: null, Patterns: [AliasPattern alias, Pattern.Variable firstState]
                    } special
                    || (alias.Left as Pattern.Literal ?? alias.Right as Pattern.Literal) is not { Value: Atom tag }
                    || (alias.Left as Pattern.Variable ?? alias.Right as Pattern.Variable) is not { } firstReason
                    || !DistinctBindings(firstReason, firstState)
                    || ReadReport(
                        special,
                        firstReason,
                        firstState,
                        tag
                    ) is not { } fast)
                {
                    return false;
                }

                int next = Label();
                EmitConfigurationAtomTest(tag, next);
                fast();
                Mark(next);
            }

            normal();

            return true;

            Action? ReadReport(
                Clause clause,
                Pattern.Variable why,
                Pattern.Variable current,
                Atom? known
            )
            {
                if (clause.Body is not Expr.Sequence { Items: [Expr.Call report, .., Expr.Literal result] } body
                    || !TryResolveOrdinaryCallTarget(report, out _)
                    || report.Arguments is not [.., Expr.List
                    {
                        Items: [var line, Expr.Variable source], Tail: Expr.List { Tail: null, Items: [Expr.Call self, Expr.Variable last] }
                    } list]
                    || !TryFoldSourceConstant(line, out Term origin)
                    || source.Name != current.Name || !IsReceiverSelf(self) || last.Name != why.Name
                    || report.Arguments.SkipLast(1).Any(argument => !TryFoldSourceConstant(argument, out _)))
                {
                    return null;
                }

                var calls = new List<(Expr.Call Producer, Term Argument)>();
                var names = new List<Pattern.Variable>();
                Expr.Call? finish = null;
                Term? format = null;
                if (body.Items.Count > 2)
                {
                    if (known is not null || body.Items.Count < 4 || body.Items[^2] is not Expr.Call
                        {
                            Arguments: [var message, Expr.List { Tail: null, Items: var values }]
                        } flush
                        || !TryResolveOrdinaryCallTarget(flush, out _) || !TryFoldSourceConstant(message, out format))
                    {
                        return null;
                    }

                    foreach (var item in body.Items.Skip(1).SkipLast(2))
                    {
                        if (item is not Expr.Match
                            {
                                Pattern: Pattern.Variable id,
                                Value: Expr.Call { DynamicRemote: false, Arguments: [var input] } producer
                            }
                            || !(TryResolveOrdinaryCallTarget(producer, out _) || producer.Module == ErlangModuleNames.Module
                                && producer.Function == MemoryQueryFunction)
                            || !TryFoldSourceConstant(input, out Term constant))
                        {
                            return null;
                        }

                        names.Add(id);
                        calls.Add((producer, constant));
                    }

                    if (!DistinctBindings([why, current, .. names]) || !MatchesVariables(values, [.. names, why]))
                    {
                        return null;
                    }

                    finish = flush;
                }

                // Reserve self before right-to-left cons construction. Its register
                // may overlap the reason only after spilling or constant propagation.
                int count = calls.Count;
                int selfRegister = count == 0 && known is null ? 2 : 0;
                var inputs = new Dictionary<string, int> { [current.Name] = 1, [string.Empty] = selfRegister };
                var saved = new Dictionary<string, int>();
                if (count > 0)
                {
                    saved.Add(why.Name, count - 1);
                }
                else if (known is null)
                {
                    inputs.Add(why.Name, 0);
                }

                Expr tail = known is null ? last : new Expr.Literal(known);
                var payload = list with { Tail = null, Items = [new Expr.Literal(origin), source, new Expr.Variable(string.Empty), tail] };
                Expr[] arguments = [.. report.Arguments.SkipLast(1), payload];
                if (ReadCallArgumentConstructions(
                    arguments,
                    -1,
                    saved,
                    inputs: inputs
                ) is not { } plan)
                {
                    return null;
                }

                return () =>
                {
                    EmitFrameAllocation(function.Arity, count, plan.Constructions.Sum(item => item.HeapWords));
                    if (count > 0)
                    {
                        EmitFrameInitialization(0, count - 1);
                        SaveOutgoingX(0, count - 1);
                    }

                    EmitReceiverSelf(selfRegister);
                    EmitCallArgumentConstructions(plan, -1, heapChecked: true);
                    var at = EmitBranchCall(report, location);
                    for (int index = 0; index < count; index++)
                    {
                        if (index > 0)
                        {
                            SaveOutgoingX(0, count - index - 1);
                        }

                        owner.EmitConstant(calls[index].Argument, 0);
                        at = EmitBranchCall(calls[index].Producer, at);
                    }

                    if (finish is not null)
                    {
                        EmitOwnedRecordHeap((count + 1) * ConsHeapWords, 1);
                        EmitBranchCons(() => owner.Operand(YRegisterTag, count - 1), null, 1);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, count == 1 ? 1 : 0);
                        for (int slot = 0; slot < count - 1; slot++)
                        {
                            EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, slot == count - 2 ? 1 : 0);
                        }

                        EmitRangeTrim(count, 0);
                        owner.EmitConstant(format!, 0);
                        EmitBranchCall(finish, at);
                    }

                    owner.EmitConstant(result.Value, 0);
                    owner.EmitFrameReturn(0);
                };
            }
        }


        // A guarded callback reads three fields from a tuple held in the
        // state record. Delay the frame until every clause head has matched.
        private bool TryEmitRecordCallbackMessage(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Variable sender,
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom data }, Pattern.Variable payload] }]
                    }, AliasPattern alias],
                    Body: Expr.Sequence { Items: [.., Expr.Tuple { Items: [Expr.Literal normal, Expr.Variable kept] }] } sequence
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom close }, Pattern.Variable source,
                        Pattern.Variable error]
                    }, Pattern.Variable original], Body: Expr.Tuple
                    {
                        Items: [Expr.Literal stop,
                        Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable why] },
                        Expr.RecordUpdate { Value: Expr.Variable receiver, Fields: [{ Value: Expr.Literal replacement } field] } update]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable ignored, Pattern.Variable other],
                    Body: Expr.Tuple { Items: [Expr.Literal defaultTag, Expr.Variable defaultValue] }
                } fallback]
                || !TryReadPatternAlias(alias, out var state, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } record
                || state.Name != kept.Name || tag.Name != update.Name || record.Items.Count != update.Arity
                || !DistinctBindings(error, original) || !IsWildcard(source) && (source.Name == error.Name || source.Name == original.Name)
                || why.Name != error.Name || receiver.Name != original.Name || !HasUnconditionalParameters(fallback)
                || other.Name != defaultValue.Name || !normal.Value.Equals(defaultTag.Value)
                || record.Items.Skip(1).Count(item => item is Erlang.Pattern.Tuple) != 1
                || record.Items.Skip(1).Any(item => item is not Erlang.Pattern.Tuple && item is not Pattern.Variable { Name: VariableScopeNames.Wildcard }))
            {
                return false;
            }

            int callbackIndex = Array.FindIndex(record.Items.ToArray(), item => item is Erlang.Pattern.Tuple);
            if (record.Items[callbackIndex] is not Pattern.Tuple
                {
                    Items: [Pattern.Variable module, Pattern.Variable method,
                    Pattern.Variable args]
                }
                || !DistinctBindings(
                    module,
                    method,
                    args,
                    state,
                    payload
                )
                || !IsWildcard(sender) && !DistinctBindings(
                    module,
                    method,
                    args,
                    state,
                    payload,
                    sender
                ))
            {
                return false;
            }

            Expr.Call? prepare = null;
            Expr.Binary? post = null;
            int recipient = 0;
            Term? command = null;
            string input = payload.Name;
            if (sequence.Items is [Expr.Match
                {
                    Pattern: Pattern.Variable saved,
                    Value: Expr.Call { Arguments: [Expr.Variable read] } transform
                }, Expr.Call,
                    Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.RecordAccess { Value: Expr.Variable from } dest,
                    Right: Expr.Tuple { Items: [Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, var value] }
                } send, _]
                && read.Name == payload.Name && TryResolveOrdinaryCallTarget(transform, out _)
                && !IsWildcard(saved) && !function.Clauses[0].Patterns.SelectMany(Semantics.Variables).Contains(saved.Name)
                && from.Name == state.Name && dest.Arity == update.Arity && dest.Name == tag.Name
                && owner.ResolvesErlangBif(self) && TryFoldSourceConstant(value, out command))
            {
                prepare = transform;
                post = send;
                recipient = dest.Index;
                input = saved.Name;
            }
            else if (sequence.Items.Count != 2)
            {
                return false;
            }

            if (sequence.Items[prepare is null ? 0 : 1] is not Expr.Call
                {
                    Function: AutoImportNames.Apply,
                    DynamicRemote: false, Arguments: [Expr.Variable m, Expr.Variable f, Expr.List
                    {
                        Items: [Expr.Variable element],
                        Tail: Expr.Variable tail
                    }]
                } apply
                || !owner.ResolvesErlangBif(apply) || m.Name != module.Name || f.Name != method.Name
                || element.Name != input || tail.Name != args.Name)
            {
                return false;
            }

            int terminal = Label();
            int message = Label();
            int otherwise = Label();
            int invalid = Label();
            owner.EmitTupleArityDispatch(otherwise, [(2, message), (3, terminal)]);
            Mark(terminal);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, close.Name, otherwise);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                1,
                tag,
                update.Arity
            );
            EmitOwnedRecordHeap(update.Arity + 1 + 3 + 4, 2);
            owner.Op(UpdateRecord, AtomTag, owner.Intern(update.Arity < RecordUpdateArityLimit ? ReuseRecordUpdateHint : RecordCopyHint));
            owner.Operand(BeamWire.UnsignedTag, update.Arity);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, field.Index + 1);
            owner.LiteralOperand(replacement.Value);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(reason.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(stop.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            Mark(message);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitRecordTest(
                otherwise,
                XRegisterTag,
                0,
                data,
                2
            );
            owner.EmitRecordTest(
                otherwise,
                XRegisterTag,
                1,
                tag,
                update.Arity
            );
            owner.EmitTuplePart(1, callbackIndex, 2);
            EmitTupleArityGuard(2, 3, otherwise);
            var at = location;
            if (prepare is not null)
            {
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                owner.EmitTuplePart(0, 1, 0);
                at = EmitBranchCall(prepare, at);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.EmitTuplePart(
                    0,
                    2,
                    1,
                    YRegisterTag
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 2);
                owner.EmitTuplePart(
                    0,
                    0,
                    0,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    0,
                    1,
                    1,
                    YRegisterTag
                );
                EmitRangeTrim(1, 1);
            }
            else
            {
                EmitFrameAllocation(3, 1, ConsHeapWords);
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTuplePart(2, 2, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                owner.EmitTuplePart(2, 0, 1);
                owner.EmitTuplePart(2, 1, 2);
                owner.Op(Swap, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
            }

            at = EmitBranchCall(apply with { Module = ErlangModuleNames.Module }, at);
            if (post is not null)
            {
                EmitOwnedRecordHeap(3, 0);
                EmitReceiverSelf(0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(command!);
                owner.EmitTuplePart(
                    0,
                    recipient,
                    0,
                    YRegisterTag
                );
                owner.EmitArithmeticLine(post.SourceLine, ref at);
                owner.instructions.WriteByte(Send);
            }

            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(normal.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(otherwise);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(normal.Value);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }
    }
}
