using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SpawnedMailbox(
            Expr.Call Fresh,
            Expr.Call Spawn,
            Atom Module,
            Atom Method,
            Expr.Call Tail
        );

        private SpawnedMailbox? ReadSpawnedMailbox(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable state, Pattern.Variable option],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable token,
                            Value: Expr.Call { Function: AutoImportNames.MakeRef, Arguments: [], DynamicRemote: false } fresh
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable pid,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.SpawnLink or AutoImportNames.Spawn,
                                Arguments: [Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom method },
                            Expr.List
                                {
                                    Tail: null, Items: [
                                Expr.Variable tag, Expr.Variable initial,
                                Expr.Call { Function: AutoImportNames.Self, DynamicRemote: false, Arguments: [] } self, Expr.Variable last]
                                }]
                            } spawn
                        },
                    Expr.Call next]
                    }
                }]
                || !DistinctBindings(
                    state,
                    option,
                    token,
                    pid
                ) || !owner.ResolvesErlangBif(fresh)
                || !owner.ResolvesErlangBif(spawn) || !owner.ResolvesErlangBif(self)
                || tag.Name != token.Name || initial.Name != state.Name || last.Name != option.Name
                || !MatchesVariables(
                    next.Arguments,
                    pid,
                    token,
                    state,
                    option
                ) || !HasOrdinaryClosedTryTarget(next))
            {
                return null;
            }

            return new(
                fresh,
                spawn,
                module,
                method,
                next
            );
        }

        private void EmitSpawnedMailbox(SpawnedMailbox seed)
        {
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            // A resolved make_ref/0 cannot fail and does not own a line.
            Call(ErlangModuleNames.Module, seed.Fresh.Function, 0);
            var at = location;
            EmitOwnedRecordHeap(4 * ConsHeapWords, 1);
            EmitReceiverSelf(1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 2);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(seed.Method, 1);
            owner.EmitConstant(seed.Module, 0);
            EmitBranchCall(seed.Spawn, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 2);
            EmitTailLocal(owner.LocalCallTarget(seed.Tail.Function, 4, entries[(seed.Tail.Function, 4)]), 4, 3);
        }

        private sealed record ForwardedMailbox(
            Pattern.Variable[] Arguments,
            int State,
            Integer Position,
            Atom Kind,
            Expr.Call Relay,
            Expr.Call Update,
            Expr.Call Tail
        );

        // Both the selected effect and the final catch-all consume X0.
        // Read element/2 into a different register so a failed guard leaves
        // the original message available to all remaining clauses.
        private ForwardedMailbox? ReadForwardedMailbox(FunctionDefinition function, int stateIndex)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                        {
                            Patterns: [Pattern.Variable message],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.Call
                                {
                                    Function: AutoImportNames.Element, DynamicRemote: false, Arguments: [
                                Expr.Literal { Value: Integer position }, Expr.Variable value]
                                } test,
                                Right: Expr.Literal { Value: Atom kind }
                            },
                            Body: Expr.Sequence { Items: [var effect, Expr.Call repeat] }
                        },
                    ..,
                        {
                            Guard: null, Patterns: [Pattern.Variable other],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Pattern.Variable updated, Value: Expr.Call update },
                            Expr.Call next]
                            }
                        }]
                    }
                } clause] || !HasUnconditionalParameters(clause) || !owner.ResolvesErlangBif(test)
                || message.Name != value.Name || position.Value.Sign <= 0
                || repeat.Function != function.Name || next.Function != function.Name
                || !HasOrdinaryClosedTryTarget(repeat) || !HasOrdinaryClosedTryTarget(next) || !HasOrdinaryClosedTryTarget(update))
            {
                return null;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, message]) || !DistinctBindings([.. inputs, other, updated])
                || !MatchesVariables(repeat.Arguments, inputs) || !MatchesVariables(update.Arguments, other, inputs[stateIndex])
                || (effect is Expr.Match ignored && IsEffectWildcard(ignored.Pattern) ? ignored.Value : effect) is not Expr.Call relay
                || !MatchesVariables(relay.Arguments, message, inputs[stateIndex]) || !HasOrdinaryClosedTryTarget(relay))
            {
                return null;
            }

            var expected = inputs.ToArray();
            expected[stateIndex] = updated;
            if (!MatchesVariables(next.Arguments, expected))
            {
                return null;
            }

            return new(
                inputs,
                stateIndex,
                position,
                kind,
                relay,
                update,
                repeat
            );
        }

        private void EmitMailboxLoop(ForwardedMailbox loop, Action<int, int> dispatch)
        {
            int width = loop.Arguments.Length;
            int entry = owner.LocalCallTarget(loop.Tail.Function, width, entries[(loop.Tail.Function, width)]);
            int scan = Label();
            int wait = Label();
            int next = Label();
            int other = Label();
            int slot = width - loop.State - 1;
            EmitFrameAllocation(width, width);
            for (int i = 0; i < width; i++)
            {
                SaveOutgoingX(width - i - 1, i);
            }

            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitElementInstruction(next);
            owner.LiteralOperand(loop.Position);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitColumnComparison(1, loop.Kind, next);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(slot, 1);
            EmitBranchCall(loop.Relay, location);
            EmitMailboxRepeat(entry, width);
            Mark(next);
            dispatch(other, entry);
            Mark(other);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(slot, 1);
            var keep = loop.Arguments.Select((arg, index) => (arg.Name, Index: index))
                .Where(item => item.Index != loop.State).ToDictionary(item => item.Name, item => width - item.Index - 1);
            int frame = CompactCallSlots(keep, width);
            EmitBranchCall(loop.Update, location);
            CopyColumnX(0, loop.State);
            foreach (var (name, index) in keep.OrderBy(pair => pair.Value))
            {
                ReloadOutgoingY(index, Array.FindIndex(loop.Arguments, arg => arg.Name == name));
            }
            EmitTailLocal(entry, width, frame);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
        }

        private void EmitMailboxRepeat(int entry, int width)
        {
            for (int i = 0; i < width; i++)
            {
                ReloadOutgoingY(i, width - 1 - i);
            }
            EmitTailLocal(entry, width, width);
        }

        private bool TryEmitIndependentMonitorReply(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable target, Pattern.Variable payload],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable ticket,
                            Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments: [] } fresh
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable reference,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Monitor,
                                Arguments: [Expr.Literal { Value: Atom kind }, Expr.Variable watched]
                            } monitor
                        },
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                            Right: Expr.Tuple
                            {
                                Items: [
                            Expr.Variable message, Expr.Variable sent,
                            Expr.Call { DynamicRemote: false, Function: AutoImportNames.Self, Arguments: [] } self]
                            }
                        } send,
                    Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [
                                Pattern.Literal { Value: Atom exit }, Pattern.Variable received,
                                Pattern.Literal { Value: Atom type }, var ignored, Pattern.Variable detail]
                                }],
                                Body: Expr.Literal failure
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable result] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Call
                                    {
                                        DynamicRemote: false, Function: AutoImportNames.Demonitor, Arguments: [Expr.Variable cancel, var options]
                                    } demonitor,
                                Expr.Variable returned]
                                }
                            }]
                        }]
                    }
                }] || !DistinctBindings(
                    target,
                    payload,
                    ticket,
                    reference,
                    result
                ) || !IsEffectWildcard(ignored)
                || !IsWildcard(detail) && !DistinctBindings(
                    target,
                    payload,
                    ticket,
                    reference,
                    detail
                )
                || !owner.ResolvesErlangBif(fresh) || !owner.ResolvesErlangBif(monitor)
                || !owner.ResolvesErlangBif(self) || !owner.ResolvesErlangBif(demonitor)
                || watched.Name != target.Name || recipient.Name != target.Name || message.Name != payload.Name
                || ticket.Name != sent.Name || ticket.Name != key.Name || reference.Name != received.Name
                || reference.Name != cancel.Name || result.Name != returned.Name || !TryFoldSourceConstant(options, out var flags))
            {
                return false;
            }

            // The monitor's marker is reserved before the call can enqueue
            // its notification. The reply uses a separate, earlier reference.
            // Do not use the monitor marker as a common scan starting point.
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            // A resolved make_ref/0 cannot fail and does not own a line.
            Call(ErlangModuleNames.Module, fresh.Function, 0);
            var at = location;
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 1);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(kind, 0);
            at = EmitBranchCall(monitor, at);
            EmitOwnedRecordHeap(4, 1);
            EmitReceiverSelf(1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ReceiveMarkerBind, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ExchangeColumn(3);
            EmitFrameInitialization(1, 3);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);

            int scan = Label();
            int wait = Label();
            int rejected = Label();
            int notification = Label();
            int reply = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(rejected, [(2, reply), (5, notification)]);
            Mark(notification);
            EmitMailboxFields(3);
            EmitColumnComparison(1, exit, rejected);
            EmitColumnComparison(0, type, rejected);
            owner.Op(ExactEqualTest, LabelTag, rejected);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTypedRegister(3, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 3);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(failure.Value, 0);
            owner.EmitFrameReturn(4);

            Mark(reply);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(ExactEqualTest, LabelTag, rejected);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(0, ReferenceTypeBits, registerTag: YRegisterTag);
            SaveOutgoingX(0, 2);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(flags, 1);
            EmitRangeTrim(2, 2);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(demonitor, at);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 1);
            EmitSavedRecordField(0, 1, 0);
            owner.EmitFrameReturn(2);

            Mark(rejected);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }

        private bool TryEmitMailboxColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || function.Arity is not (2 or 4))
            {
                return false;
            }
            if (TryEmitIndependentMonitorReply(function))
            {
                return true;
            }

            if (ReadSpawnedMailbox(function) is { } seed)
            {
                EmitSpawnedMailbox(seed);

                return true;
            }
            if (function.Clauses is not [{ Body: Expr.Receive receive }])
            {
                return false;
            }

            if (function.Arity == 2 && receive.Clauses is [_,
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable who, var any] }],
                    Body: Expr.Literal done
                }, _]
                && IsEffectWildcard(any) && ReadForwardedMailbox(function, 1) is { } simple && simple.Arguments[0].Name == who.Name)
            {
                EmitMailboxLoop(
                    simple,
                    (other, _) =>
                {
                    EmitDetailRecordTest(
                        0,
                        3,
                        tag,
                        other
                    );
                    owner.EmitTuplePart(0, 1, 1);
                    owner.Op(ExactEqualTest, LabelTag, other);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(YRegisterTag, 1);
                    owner.instructions.WriteByte(RemoveMessage);
                    owner.EmitConstant(done.Value, 0);
                    owner.EmitFrameReturn(2);
                }
                );

                return true;
            }

            if (function.Arity != 4 || receive.Clauses is not [
                _,
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable token, Pattern.Variable reply] }],
                    Body: Expr.Variable returned
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [
                    Pattern.Literal { Value: Atom exit }, Pattern.Variable pid, Pattern.Variable reason]
                    }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom error }, Expr.Variable why] }
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom request }, Pattern.Variable sender] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable destination,
                            Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom response }, Expr.Variable payload] }
                        } send, Expr.Call repeat]
                    }
                },
                _] || ReadForwardedMailbox(function, 2) is not { } loop
                || token.Name != loop.Arguments[1].Name || pid.Name != loop.Arguments[0].Name
                || reply.Name != returned.Name || reason.Name != why.Name || sender.Name != destination.Name
                || payload.Name != loop.Arguments[3].Name || !DistinctBindings([.. loop.Arguments, reply])
                || !DistinctBindings([.. loop.Arguments, reason]) || !DistinctBindings([.. loop.Arguments, sender])
                || repeat.Function != function.Name || !HasOrdinaryClosedTryTarget(repeat) || !MatchesVariables(repeat.Arguments, loop.Arguments))
            {
                return false;
            }

            // Prove both correlation columns on every entrance. Recursive
            // invocations above have already been checked for forwarding.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                {
                    if (ReferenceEquals(caller, function))
                    {
                        return ReferenceEquals(site, repeat) || ReferenceEquals(site, loop.Tail)
                            || ReferenceEquals(site, ((Expr.Sequence)receive.Clauses[^1].Body).Items[^1]);
                    }

                    seeded = true;

                    return ReadSpawnedMailbox(caller) is { } start && ReferenceEquals(start.Tail, site);
                }
            ) || !seeded)
            {
                return false;
            }

            EmitMailboxLoop(
                loop,
                (other, entry) =>
            {
                int triple = Label();
                int pair = Label();
                int query = Label();
                owner.EmitTupleArityDispatch(other, [(2, pair), (3, triple)]);
                Mark(triple);
                EmitMailboxFields(2, keepMessage: true);
                EmitColumnComparison(1, exit, other);
                owner.Op(ExactEqualTest, LabelTag, other);
                owner.Operand(XRegisterTag, 2);
                owner.EmitTypedRegister(3, PidTypeBits, registerTag: YRegisterTag);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, 2, 0);
                owner.instructions.WriteByte(RemoveMessage);
                EmitTaggedValue(error, 0, 0);
                owner.EmitFrameReturn(4);
                Mark(pair);
                EmitMailboxFields(2, keepMessage: true);
                owner.Op(ExactEqualTest, LabelTag, query);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTypedRegister(2, ReferenceTypeBits, registerTag: YRegisterTag);
                owner.MoveToX0(XRegisterTag, 2);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitFrameReturn(4);
                Mark(query);
                EmitColumnComparison(1, request, other);
                EmitOwnedRecordHeap(3, 3);
                owner.MoveToX0(XRegisterTag, 2);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(response);
                owner.Operand(YRegisterTag, 0);
                var at = location;
                owner.EmitArithmeticLine(send.SourceLine, ref at);
                owner.instructions.WriteByte(Send);
                EmitMailboxRepeat(entry, 4);
            }
            );

            return true;
        }

        private bool TryEmitForwardReceivedMessageLoop(FunctionDefinition function)
        {
            if (TryEmitMailboxColumns(function))
            {
                return true;
            }

            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || function.Clauses is not
                [
                    {
                        Guard: null,
                        Patterns: [Pattern.Variable recipient],
                        Body: Expr.Receive
                        {
                            Timeout: null, After: null, Clauses:
                            [
                                {
                                    Guard: null,
                                    Patterns: [Pattern.Variable message],
                                    Body: Expr.Sequence
                                    {
                                        Items:
                                        [
                                            Expr.Binary
                                        {
                                            Operator: ErlangOperators.Send,
                                            Left: Expr.Variable destination,
                                            Right: Expr.Variable payload
                                        } send,
                                            Expr.Call
                                        {
                                            Module: null, DynamicRemote: false,
                                            Arguments: [Expr.Variable retained]
                                        } tail
                                        ]
                                    }
                                }
                            ]
                        }
                    }
                ]
                || !DistinctBindings(recipient, message)
                || destination.Name != recipient.Name || payload.Name != message.Name
                || retained.Name != recipient.Name || tail.Function != function.Name)
            {
                return false;
            }

            int scan = Label();
            int wait = Label();
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.instructions.WriteByte(RemoveMessage);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            var previous = location;
            owner.EmitArithmeticLine(send.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 1);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }
    }
}
