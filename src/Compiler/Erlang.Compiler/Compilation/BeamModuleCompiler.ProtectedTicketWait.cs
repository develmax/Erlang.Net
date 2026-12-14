using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A receive marker belongs to the fresh reference, not to a
        // particular message tag. Every successful receive path must
        // compare the original reference before removing the message.
        private sealed record TicketWait(
            Atom Message,
            Expr.Call Success,
            Integer Timeout,
            Expr.Call Expire,
            Atom Reason,
            Atom Class,
            Atom Outer,
            Atom Inner,
            Expr.Call Cleanup,
            Term Failed
        );

        private TicketWait? ReadTicketWait(
            Expr.Try block,
            Erlang.Pattern.Variable reference,
            Erlang.Pattern.Variable manager,
            Erlang.Pattern.Variable[] scope
        )
        {
            if (block is not
                {
                    After: null, Clauses.Count: 0,
                    Body: Expr.Receive
                    {
                        Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom message }, Erlang.Pattern.Variable pinned, Erlang.Pattern.Variable reply]
                                }],
                                Body: Expr.Call { Arguments: [Expr.Variable first, ..] } accept
                            }
                        ],
                        Timeout: Expr.Literal { Value: Integer timeout },
                        After: Expr.Call
                        {
                            Function: AutoImportNames.Error, DynamicRemote: false,
                            Arguments: [Expr.Literal { Value: Atom reason }]
                        } expire
                    },
                    Catches: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom kind },
                            Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom outer },
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, Erlang.Pattern.Variable detail] }]
                            },
                            var stack]
                        }], Body: Expr.Tuple { Items: [Expr.Literal returned, Expr.Variable payload] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal sameClass, Erlang.Pattern.Literal sameReason, var trace]
                        }],
                        Body: Expr.Sequence { Items: [Expr.Call release, var result] }
                    }
                    ]
                }
                || pinned.Name != reference.Name || first.Name != reply.Name || timeout.Value <= 0 || timeout.Value > uint.MaxValue
                || !DistinctBindings([.. scope, reply]) || !DistinctBindings([.. scope, detail])
                || !IsEffectWildcard(stack) || !IsEffectWildcard(trace) || !owner.ResolvesErlangBif(expire)
                || !inner.Equals(returned.Value) || detail.Name != payload.Name
                || !kind.Equals(sameClass.Value) || !reason.Equals(sameReason.Value)
                || !MatchesVariables(release.Arguments, manager, reference)
                || !BindActionCall(ref accept) || !BindActionCall(ref release) || !TryFoldSourceConstant(result, out var failed))
            {
                return null;
            }

            return new(
                message,
                accept,
                timeout,
                expire,
                reason,
                kind,
                outer,
                inner,
                release,
                failed
            );
        }

        private bool TryEmitProtectedTicket(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.ReceiveOptimizationEnabled || function.Arity is < 3 or >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: var parameters,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable reference, Value: Expr.Call
                            { Function: AutoImportNames.MakeRef, DynamicRemote: false, Arguments.Count: 0 } make
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable prepared, Value: Expr.Call
                            {
                                Arguments: [Expr.Literal option, Expr.List
                                {
                                    Tail: null, Items: [
                                Expr.Tuple
                                    {
                                        Items: [Expr.Literal tag, Expr.Call
                                        { Function: AutoImportNames.Self, DynamicRemote: false, Arguments.Count: 0 } self]
                                    }
                            ]
                                }, Expr.Variable source, ..]
                            } prepare
                        },
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable receiver, Expr.Map { Base: null } request] } send,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable ignored] }],
                                Body: Expr.Try block
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable direct }
                            ]
                        }
                    ]
                    }
                } row]
                || !HasUnconditionalParameters(row) || !owner.ResolvesErlangBif(make) || !owner.ResolvesErlangBif(self)
                || !BindActionCall(ref prepare) || !BindActionCall(ref send) || prepare.Arguments.Count >= FirstReservedXRegister
                || prepare.Arguments.Skip(3).Any(value => value is not Expr.Literal))
            {
                return false;
            }

            var inputs = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            Erlang.Pattern.Variable[] scope = [.. inputs, reference, prepared];
            if (!DistinctBindings(scope) || other.Name != direct.Name || !DistinctBindings([.. scope, other])
                || !IsWildcard(ignored) && !DistinctBindings([.. scope, ignored])
                || inputs.FirstOrDefault(v => v.Name == receiver.Name) is not { } manager
                || source.Name == manager.Name || !inputs.Any(v => v.Name == source.Name)
                || ReadTicketWait(
                    block,
                    reference,
                    manager,
                    IsWildcard(ignored) ? scope : [.. scope, ignored]
                ) is not { } wait)
            {
                return false;
            }

            // Only the request needs the short-lived input. Its slot can
            // hold the exception tag once the call has returned. The marker
            // dies after binding and the option argument dies at the first
            // call. Reuse both slots before the protected region.
            var captured = wait.Success.Arguments.Skip(1).OfType<Expr.Variable>().Select(v => v.Name).ToArray();
            if (captured.Length != wait.Success.Arguments.Count - 1 || captured.Length != inputs.Length - 2
                || captured.Distinct().Count() != captured.Length || !captured.Contains(prepared.Name)
                || captured.Any(name => name != prepared.Name && !inputs.Any(v => v.Name == name && name != source.Name && name != manager.Name)))
            {
                return false;
            }

            int frame = inputs.Length + 1;
            int handler = frame - 1;
            var saved = inputs.Select((v, i) => (v.Name, Register: i))
                .OrderBy(pair => pair.Name != source.Name && pair.Name != manager.Name && !captured.Contains(pair.Name))
                .ThenByDescending(pair => pair.Register).ToArray();
            var slots = saved.Select((pair, i) => (pair.Name, Slot: i + 1)).ToDictionary(pair => pair.Name, pair => pair.Slot);
            int ticket = slots[source.Name];
            int target = slots[manager.Name];
            slots.Remove(source.Name);
            slots.Add(reference.Name, ticket);
            slots.Add(prepared.Name, 0);
            var values = slots.ToDictionary(kv => kv.Key, kv => kv.Value == 0
                ? (XRegisterTag, 0) : (YRegisterTag, frame - 1 - kv.Value));
            if (PlanConstructedMap(
                request,
                frame,
                values,
                new(),
                outputRegister: 1,
                retainedPrefix: 1
            ) is not { } map)
            {
                return false;
            }

            EmitFrameAllocation(inputs.Length, frame);
            for (int i = 0; i < saved.Length; i++)
            {
                SaveOutgoingX(saved[i].Register, i + 1);
            }

            owner.Op(ReceiveMarkerReserve, YRegisterTag, 0);
            // Safe external BIFs do not install a new error location.
            Call(ErlangModuleNames.Module, make.Function, 0);
            var at = location;
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(ticket, 2);
            SaveOutgoingX(0, ticket);
            for (int i = 3; i < prepare.Arguments.Count; i++)
            {
                owner.EmitConstant(((Expr.Literal)prepare.Arguments[i]).Value, i);
            }

            owner.EmitSlotKills([0]);
            owner.EmitConstant(option.Value, 0);
            at = EmitBranchCall(prepare, at);
            EmitOwnedRecordHeap(map.Words, 1);
            map.Emit();
            SaveOutgoingX(0, 0);
            owner.EmitSlotKills([handler]);
            ReloadOutgoingY(target, 0);
            at = EmitBranchCall(send, at);
            int bypass = Label();
            owner.EmitTupleCheck(0, 2, bypass);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, success.Name, bypass);
            EmitProtectedWait(
                wait,
                frame,
                slots,
                ticket,
                target,
                at
            );
            Mark(bypass);
            owner.Op(ReceiveMarkerClear, YRegisterTag, ticket);
            owner.EmitFrameReturn(frame);

            return true;
        }

        private void EmitProtectedWait(
            TicketWait wait,
            int frame,
            Dictionary<string, int> slots,
            int ticket,
            int target,
            BeamSourceLocation at
        )
        {
            int handler = frame - 1;
            int caught = Label();
            int scan = Label();
            int retry = Label();
            int after = Label();
            owner.Op(TryEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, caught);
            owner.Op(ReceiveMarkerUse, YRegisterTag, ticket);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, after);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                wait.Message,
                retry
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitReceiveCompare(
                1,
                ticket,
                retry,
                true
            );
            owner.Op(ReceiveMarkerClear, YRegisterTag, ticket);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTuplePart(0, 2, 0);
            var kills = new SortedSet<int>();
            for (int i = wait.Success.Arguments.Count - 1; i > 0; i--)
            {
                int slot = slots[((Expr.Variable)wait.Success.Arguments[i]).Name];
                ReloadOutgoingY(slot, i);
                kills.Add(slot);
            }

            owner.EmitSlotKills(kills.ToArray());
            EmitBranchCall(wait.Success, at);
            owner.Op(TryEnd, YRegisterTag, handler);
            owner.EmitFrameReturn(frame);
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            EmitLiteralWaitTimeout(scan, after, wait.Timeout);
            owner.Op(ReceiveMarkerClear, YRegisterTag, ticket);
            owner.EmitConstant(wait.Reason, 0);
            EmitBranchCall(wait.Expire with
            {
                Module = ErlangModuleNames.Module
            }, at);

            int scalar = Label();
            int propagate = Label();
            EmitMatchedExceptionClass(
                caught,
                handler,
                wait.Class,
                propagate
            );
            EmitProjectionTest(IsTuple, 1, scalar);
            EmitProvenTupleTag(
                1,
                wait.Outer,
                2,
                propagate
            );
            owner.EmitTuplePart(1, 1, 0);
            EmitDetailRecordTest(
                0,
                2,
                wait.Inner,
                propagate
            );
            owner.EmitFrameReturn(frame);
            Mark(scalar);
            owner.EmitAtomTest(1, wait.Reason.Name, propagate);
            ReloadOutgoingY(ticket, 1);
            ReloadOutgoingY(target, 0);
            EmitRangeTrim(frame, 0);
            EmitBranchCall(wait.Cleanup, at);
            owner.EmitConstant(wait.Failed, 0);
            owner.EmitFrameReturn(0);
            EmitUncaughtException(propagate);
        }
    }
}
