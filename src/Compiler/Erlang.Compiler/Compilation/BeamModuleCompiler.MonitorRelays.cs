using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Trace the argument through the invocation, never through generic
        // free-variable walks that could silently cross a shadowing fun.
        private (Atom Constant, Atom Alternative)? ReadSpawnOrigins(FunctionDefinition target)
        {
            if (!CanEmitClosedTryTuple(target) || target.Arity != 4)
            {
                return null;
            }

            Atom? constant = null;
            Atom? alternative = null;
            bool valid = HasOnlyLocalCalls(
                target,
                4,
                (caller, site) =>
            {
                var signature = (caller.Name, caller.Arity);
                if (owner.IsDeclaredNative(signature) || !caller.Clauses.Any(row =>
                        ReadSpawnTicket(row) is { } ticket && ReferenceEquals(ticket.Target, site))
                    || owner.ReadStructuralEntryAtoms(signature, 2) is not { Count: 1 } names
                    || constant is not null && !constant.Equals(names.Single()))
                {
                    return false;
                }

                constant = names.Single();

                return HasOnlyLocalCalls(
                    caller,
                    3,
                    (source, call) =>
                {
                    if (source.Clauses is not [{ Guard: null, Body: Expr.Case outer }]
                        || call.Arguments[1] is not Expr.Variable value)
                    {
                        return false;
                    }

                    foreach (var row in outer.Clauses)
                    {
                        if (row is
                            {
                                Patterns: [Erlang.Pattern.Variable bound],
                                Guard: Expr.GuardAlternatives
                                {
                                    Items: [
                                    var check, Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom atom }
                                    }
                                ]
                                },
                                Body: Expr.Case { Value: Expr.Catch { Operand: Expr.Call invoked } }
                            } && ReferenceEquals(invoked, call) && bound.Name == value.Name && value.Name == tested.Name
                            && IsDirectStateBif(check, AutoImportNames.IsPid, value.Name)
                            && (alternative is null || alternative.Equals(atom)))
                        {
                            alternative = atom;

                            return true;
                        }
                    }

                    return false;
                }
                );
            }
            );

            return valid && constant is not null && alternative is not null ? (constant, alternative) : null;
        }

        private sealed record Notification(
            Expr.Call Effect,
            Term Key,
            Term Value,
            Expr.Binary Send,
            Term Prefix
        );

        private Notification? ReadNotification(
            Expr effect,
            Expr transfer,
            Erlang.Pattern.Variable parent,
            Erlang.Pattern.Variable token
        )
        {
            if (effect is not Expr.Call { DynamicRemote: false, Arguments: [Expr.Literal key, Expr.Literal setting] } set
                || transfer is not Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                    Right: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable input] }
                } send || recipient.Name != parent.Name || input.Name != token.Name)
            {
                return null;
            }

            if (set.Function == AutoImportNames.ProcessFlag && owner.ResolvesErlangBif(set))
            {
                return new(
                    set with { Module = ErlangModuleNames.Module },
                    key.Value,
                    setting.Value,
                    send,
                    prefix.Value
                );
            }

            return TryResolveOrdinaryCallTarget(set, out var target)
                ? new(
                    set with { Module = target },
                    key.Value,
                    setting.Value,
                    send,
                    prefix.Value
                )
                : null;
        }

        private BeamSourceLocation EmitNotification(
            Notification plan,
            int token,
            int parent,
            BeamSourceLocation previous
        )
        {
            owner.EmitOrderedTailMoves([], [(0, plan.Key), (1, plan.Value)]);
            var at = EmitBranchCall(plan.Effect, previous);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(plan.Prefix);
            owner.Operand(YRegisterTag, token);
            if (token == 0)
            {
                EmitFrameInitialization(0, 1);
            }
            else
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    token
                );
                EmitRangeTrim(1, 3);
                parent--;
            }

            ReloadOutgoingY(parent, 0);
            owner.EmitArithmeticLine(plan.Send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);

            return at;
        }

        private bool TryEmitMonitoredNotification(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [
                        Erlang.Pattern.Variable parent, Erlang.Pattern.Variable token, Erlang.Pattern.Variable input, Erlang.Pattern.Variable key
                    ],
                    Guard: { } predicate,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Case
                        {
                            Value: Expr.Catch
                            {
                                Operand: Expr.Call
                                {
                                    DynamicRemote: false, Function: AutoImportNames.Register,
                                    Arguments: [Expr.Variable id, Expr.Call current]
                                } bind
                            },
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }], Body: Expr.Literal },
                            {
                                Guard: null, Patterns: [var other],
                                Body: Expr.Call
                                {
                                    DynamicRemote: false, Function: AutoImportNames.Exit,
                                    Arguments: [Expr.Tuple
                                    {
                                        Items: [
                                            Expr.Literal rejected, Expr.Call { Arguments: [Expr.Variable same] } lookup
                                        ]
                                    }]
                                } abort
                            }
                            ]
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable reference,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Monitor,
                                Arguments: [Expr.Literal kind, Expr.Variable watched]
                            } monitor
                        },
                        var effect, var send, Expr.Call { Module: null, DynamicRemote: false } next
                    ]
                    }
                },
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Variable sender, Erlang.Pattern.Variable tag, Erlang.Pattern.Literal { Value: Atom absent },
                        Erlang.Pattern.Variable unused
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        var alternative, var post,
                        Expr.Receive { Timeout: null, After: null, Clauses: [var terminal] }
                    ]
                    }
                }
            ] || !DistinctBindings(
                parent,
                token,
                input,
                key,
                reference
            ) || !DistinctBindings(sender, tag, unused)
                || !IsDirectStateBif(predicate, AutoImportNames.IsPid, input.Name)
                || id.Name != key.Name || !IsReceiverSelf(current) || !owner.ResolvesErlangBif(bind) || !IsEffectWildcard(other)
                || same.Name != key.Name || !TryResolveOrdinaryCallTarget(lookup, out var target) || !owner.ResolvesErlangBif(abort)
                || watched.Name != input.Name || !owner.ResolvesErlangBif(monitor)
                || !MatchesVariables(
                    next.Arguments,
                    parent,
                    input,
                    reference
                ) || !HasOrdinaryClosedTryTarget(next)
                || ReadNotification(
                    effect,
                    send,
                    parent,
                    token
                ) is not { } success
                || ReadNotification(
                    alternative,
                    post,
                    sender,
                    tag
                ) is not { } waiting
                || ReadTaggedExit(terminal, [sender.Name, tag.Name, unused.Name]) is not { } exit || exit.Subject != sender.Name
                || ReadSpawnOrigins(function) is not { } origins || !origins.Alternative.Equals(absent))
            {
                return false;
            }

            int handler = Label();
            int failed = Label();
            int idle = Label();
            int scan = Label();
            int retry = Label();
            int wait = Label();
            owner.Op(IsPid, LabelTag, idle);
            owner.EmitTypedRegister(2, PidTypeBits | AtomTypeBits);
            EmitBranchFrame(3, 0, 1);
            EmitReceiverSelf(1);
            EnterCatch(3, handler);
            owner.EmitConstant(origins.Constant, 0);
            var at = EmitBranchCall(bind with { Module = ErlangModuleNames.Module }, location);
            EndCatch(3, handler);
            owner.EmitAtomTest(0, ok.Name, failed);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(kind.Value, 0);
            var tracking = EmitBranchCall(monitor with { Module = ErlangModuleNames.Module }, at);
            SaveOutgoingX(0, 3);
            var sent = EmitNotification(
                success,
                1,
                2,
                tracking
            );
            owner.EmitOrderedTailMoves([], [], [(0, 1), (1, 0), (2, 2)]);
            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), sent, 3);
            Mark(failed);
            EmitRangeTrim(4, 0);
            owner.EmitConstant(origins.Constant, 0);
            var found = EmitBranchCall(lookup with { Module = target }, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(rejected.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(abort with { Module = ErlangModuleNames.Module }, 0, found);
            Mark(idle);
            EmitBranchFrame(2, 0);
            EmitNotification(
                waiting,
                0,
                1,
                location
            );
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTaggedExit(
                exit,
                retry,
                1,
                PidTypeBits,
                2,
                knownWidth: false
            );
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }

        private bool HasMonitoredForwardingSeed(FunctionDefinition function, Expr.Call recurse)
        {
            bool seeded = false;
            bool proven = HasOnlyLocalCalls(
                function,
                3,
                (caller, site) =>
            {
                if (ReferenceEquals(site, recurse))
                {
                    return true;
                }

                if (ReadSpawnOrigins(caller) is null)
                {
                    return false;
                }

                foreach (var row in caller.Clauses)
                {
                    if (row is
                        {
                            Patterns: [Erlang.Pattern.Variable parent, _, _, _],
                            Body: Expr.Sequence { Items: [.., Expr.Call next] } sequence
                        } && ReferenceEquals(site, next)
                        && site.Arguments is [Expr.Variable kept, _, Expr.Variable reference] && kept.Name == parent.Name)
                    {
                        foreach (var item in sequence.Items.SkipLast(1))
                        {
                            if (item is Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable result,
                                    Value: Expr.Call
                                    {
                                        DynamicRemote: false, Function: AutoImportNames.Monitor, Arguments.Count: 2
                                    } monitor
                                } && reference.Name == result.Name && owner.ResolvesErlangBif(monitor))
                            {
                                seeded = true;

                                return true;
                            }
                        }
                    }
                }

                return false;
            }
            );

            return proven && seeded;
        }

        private bool TryEmitMonitoredForwardingLoop(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable parent, Erlang.Pattern.Variable peer, Erlang.Pattern.Variable token],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            _, ..,
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Variable message],
                                Body: Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Variable payload } send
                            }
                        ]
                        } receive,
                        Expr.Call { Module: null, DynamicRemote: false } recurse
                    ]
                    }
                }
            ] || !DistinctBindings(
                parent,
                peer,
                token,
                message
            ) || target.Name != peer.Name || payload.Name != message.Name
                || recurse.Function != function.Name || !MatchesVariables(
                    recurse.Arguments,
                    parent,
                    peer,
                    token
                )
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !HasMonitoredForwardingSeed(function, recurse))
            {
                return false;
            }

            var cases = new SortedDictionary<int, (TaggedExit Exit, int Slot, int Type)>();
            foreach (var row in receive.Clauses.SkipLast(1))
            {
                if (ReadTaggedExit(row, [parent.Name, peer.Name, token.Name]) is not { } exit
                    || exit.Subject == peer.Name || !cases.TryAdd(exit.Width, exit.Subject == parent.Name
                        ? (exit, 2, PidTypeBits)
                        : (exit, 0, ReferenceTypeBits)))
                {
                    return false;
                }
            }

            int scan = Label();
            int forward = Label();
            int wait = Label();
            EmitBranchFrame(3, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            if (cases.Count == 1)
            {
                var (exit, slot, type) = cases.First().Value;
                EmitTaggedExit(
                    exit,
                    forward,
                    slot,
                    type,
                    3,
                    knownWidth: false
                );
            }
            else
            {
                var rows = cases.Reverse().Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
                owner.EmitTupleArityDispatch(forward, rows.Reverse().Select(row => (row.Key, row.Label)).ToArray());
                foreach (var (_, arm, label) in rows)
                {
                    Mark(label);
                    EmitTaggedExit(
                        arm.Exit,
                        forward,
                        arm.Slot,
                        arm.Type,
                        3,
                        knownWidth: true
                    );
                }
            }

            Mark(forward);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(1, 0);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            for (int i = 2; i >= 0; i--)
            {
                ReloadOutgoingY(2 - i, i);
            }

            EmitTailLocal(entry, 3, 3);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }
    }
}
