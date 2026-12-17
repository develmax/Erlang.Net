using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MonitorReplyPlan(
            Atom Tag,
            Atom Kind,
            Term Failure,
            Expr.Call Cleanup,
            Term Options,
            Atom Match,
            Term Prefix,
            bool Spawn
        );

        private MonitorReplyPlan? ReadMonitorReply(
            Expr.Receive receive,
            Erlang.Pattern.Variable reference,
            Erlang.Pattern.Variable? child,
            Erlang.Pattern.Variable[] visible
        )
        {
            if (receive is not
                {
                    Timeout: null, After: null, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var first, var second] }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Call
                            {
                                Function: AutoImportNames.Demonitor,
                                Arguments: [Expr.Variable token, var options]
                            } cleanup, var result]
                        }
                    },
                    { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Tuple { Items: [Expr.Literal failed, Expr.Variable same] } }]
                }
                || !TryReadPatternAlias(alias, out var message, out var shape)
                || shape is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom down },
                    Erlang.Pattern.Variable matched, Erlang.Pattern.Literal { Value: Atom kind }, var a, var b]
                }
                || !IsWildcard(a) || !IsWildcard(b) || !DistinctBindings([.. visible, message]) || message.Name != same.Name
                || matched.Name != reference.Name || token.Name != reference.Name || !owner.ResolvesErlangBif(cleanup)
                || !TryFoldSourceConstant(options, out var value))
            {
                return null;
            }

            if (child is null)
            {
                if (first is not Erlang.Pattern.Literal { Value: Atom key } || second is not Erlang.Pattern.Variable variable
                    || !DistinctBindings([.. visible, variable]) || result is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable returned] }
                    || returned.Name != variable.Name)
                {
                    return null;
                }

                return new(
                    down,
                    kind,
                    failed.Value,
                    cleanup,
                    value,
                    key,
                    tag.Value,
                    false
                );
            }

            if (first is not Erlang.Pattern.Variable item || second is not Erlang.Pattern.Variable pid || pid.Name != child.Name
                || !DistinctBindings([.. visible, item]) || result is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Variable subject, Right: Expr.Literal { Value: Atom selected }
                        },
                        Body: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable process] }
                    },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable original }]
                }
                || original.Name != item.Name || subject.Name != item.Name || process.Name != child.Name)
            {
                return null;
            }

            return new(
                down,
                kind,
                failed.Value,
                cleanup,
                value,
                selected,
                prefix.Value,
                true
            );
        }

        private void EmitMonitorReply(MonitorReplyPlan plan)
        {
            int frame = plan.Spawn ? 3 : 2;
            int reference = plan.Spawn ? 0 : 1;
            int saved = plan.Spawn ? 2 : 0;
            int scan = Label();
            int signal = Label();
            int reply = Label();
            int direct = plan.Spawn ? Label() : 0;
            int skip = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, reply), (5, signal)]);
            Mark(signal);
            for (int i = 0; i < 3; ++i)
            {
                owner.EmitTuplePart(0, i, 1 + i);
            }
            owner.EmitAtomTest(1, plan.Tag.Name, skip);
            owner.EmitAtomTest(3, plan.Kind.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTypedRegister(reference, ReferenceTypeBits, registerTag: YRegisterTag);
            EmitOwnedRecordHeap(3, 1);
            owner.Op(ReceiveMarkerClear, YRegisterTag, reference);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Failure);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
            Mark(reply);
            owner.EmitTuplePart(0, plan.Spawn ? 1 : 0, 1);
            if (plan.Spawn)
            {
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTypedRegister(1, PidTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.EmitAtomTest(1, plan.Match.Name, skip);
            }

            SaveOutgoingX(0, saved);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(plan.Options, 1);
            ReloadOutgoingY(reference, 0);
            EmitBranchCall(plan.Cleanup with { Module = ErlangModuleNames.Module }, location);
            if (!plan.Spawn)
            {
                EmitOwnedRecordHeap(3, 0);
            }
            owner.Op(ReceiveMarkerClear, YRegisterTag, reference);
            owner.EmitTuplePart(
                saved,
                plan.Spawn ? 0 : 1,
                0,
                YRegisterTag
            );
            if (plan.Spawn)
            {
                owner.EmitAtomTest(0, plan.Match.Name, direct);
                EmitOwnedRecordHeap(3, 0);
            }
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Prefix);
            owner.Operand(plan.Spawn ? YRegisterTag : XRegisterTag, plan.Spawn ? 1 : 0);
            owner.EmitFrameReturn(frame);
            if (plan.Spawn)
            {
                Mark(direct);
                owner.EmitFrameReturn(frame);
            }
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
        }

        private sealed record SignalOrigin(
            Erlang.Pattern.Variable[] Inputs,
            int Timeout,
            Expr.Call Monitor,
            Term Kind,
            string Reference,
            Expr.Call Spawn,
            Expr.Fun Closure,
            Expr.Call Transfer,
            Atom Reason,
            Atom? Default,
            Expr.Call? Retry
        );

        private SignalOrigin? ReadSignalOrigin(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses.Count is not (1 or 2)
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: var parameters, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable reference,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Monitor,
                                Arguments: [Expr.Literal kind, var subject]
                            } monitor
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable pid, Value: Expr.Call
                            {
                                DynamicRemote: false,
                                Function: AutoImportNames.SpawnLink, Arguments: [Expr.Fun
                                {
                                    SelfName: null,
                                    Clauses: [{ Patterns.Count: 0, Guard: null }]
                                } closure]
                            } spawn
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable child, Expr.Variable token, Expr.Variable limit,
                            Expr.Literal { Value: Atom reason }]
                        } transfer
                    ]
                    }
                }
                || parameters.Any(p => p is not Erlang.Pattern.Variable)
                || !owner.ResolvesErlangBif(monitor) || !owner.ResolvesErlangBif(spawn)
                || child.Name != pid.Name || token.Name != reference.Name || !HasOrdinaryClosedTryTarget(transfer))
            {
                return null;
            }

            var inputs = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            int timeout = Array.FindIndex(inputs, input => input.Name == limit.Name);
            if (timeout <= 0 || !DistinctBindings([.. inputs, reference, pid]))
            {
                return null;
            }

            bool self = subject is Expr.Call current && IsReceiverSelf(current);
            if (!self && (subject is not Expr.Variable source || inputs[^1].Name != source.Name || timeout == inputs.Length - 1))
            {
                return null;
            }

            Atom? fallback = null;
            Expr.Call? retry = null;
            if (function.Clauses.Count == 2)
            {
                var head = function.Clauses[0];
                if (self || head.Guard is not null || head.Patterns[^1] is not Erlang.Pattern.Literal { Value: Atom missing }
                    || head.Body is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [.., Expr.Call replacement] } call
                    || call.Function != function.Name || call.Arguments.Count != inputs.Length || !IsReceiverSelf(replacement))
                {
                    return null;
                }

                var forwarded = head.Patterns.SkipLast(1).OfType<Erlang.Pattern.Variable>().ToArray();
                if (forwarded.Length != inputs.Length - 1 || !DistinctBindings(forwarded)
                    || !MatchesVariables(call.Arguments.SkipLast(1).ToArray(), forwarded))
                {
                    return null;
                }

                fallback = missing;
                retry = call;
            }

            var bindings = inputs.Append(reference).ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(closure, bindings);
            if (!captures.ContainsKey(reference.Name) || captures.Count < 2
                || !self && captures.ContainsKey(inputs[^1].Name))
            {
                return null;
            }

            return new SignalOrigin(
                inputs,
                timeout,
                monitor,
                kind.Value,
                reference.Name,
                spawn,
                closure,
                transfer,
                reason,
                fallback,
                retry
            );
        }

        private bool HasSignalOrigins(FunctionDefinition function, SignalChoice row)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                4,
                (caller, site) =>
            {
                if (ReadSignalOrigin(caller) is { } source && ReferenceEquals(site, source.Transfer))
                {
                    seeded = true;

                    return true;
                }

                // A cleanup helper may tail recurse with an updated status.
                // It must have no other source of the pid or monitor reference.
                if (caller.Arity != 3 || caller.Clauses is not [
                    {
                        Guard: null, Patterns: [
                        Erlang.Pattern.Variable pid, Erlang.Pattern.Variable reference, Erlang.Pattern.Variable reason],
                        Body: Expr.Sequence { Items: [.., Expr.Call again] }
                    }]
                    || !ReferenceEquals(site, again) || !DistinctBindings(pid, reference, reason)
                    || site.Arguments is not [Expr.Variable p, Expr.Variable r, _, Expr.Variable why]
                    || p.Name != pid.Name || r.Name != reference.Name || why.Name != reason.Name)
                {
                    return false;
                }

                return HasOnlyLocalCalls(caller, 3, (_, edge) =>
                    ReferenceEquals(edge, row.OnSignal) || ReferenceEquals(edge, row.OnTimeout));
            }
            ) && seeded;
        }

        private bool TryEmitSignalOrigin(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || owner.receiveScratchRegisters is not null
                || ReadSignalOrigin(function) is not { } seed
                || !localFunctions.TryGetValue((seed.Transfer.Function, 4), out var target)
                || ReadSignalChoice(target) is not { } row || !HasSignalOrigins(target, row))
            {
                return false;
            }

            int arity = seed.Inputs.Length;
            if (seed.Retry is { } retry && seed.Default is { } absent)
            {
                int monitor = Label();
                owner.EmitAtomTest(arity - 1, absent.Name, monitor);
                EmitReceiverSelf(arity - 1);
                EmitPreparedTail(retry, location);
                Mark(monitor);
            }

            bool self = seed.Monitor.Arguments[1] is Expr.Call;
            var order = seed.Inputs.Append(new Erlang.Pattern.Variable(seed.Reference))
                .Select((item, i) => (item.Name, i)).ToDictionary(pair => pair.Name, pair => pair.i, StringComparer.Ordinal);
            var bindings = order.Keys.ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(seed.Closure, bindings);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = arity - 1; index >= 0; --index)
            {
                var name = seed.Inputs[index].Name;
                if (index == seed.Timeout || captures.ContainsKey(name))
                {
                    saved.Add(name, saved.Count + 1);
                }
            }

            int frame = saved.Count + 1;
            int oldTimeout = saved[seed.Inputs[seed.Timeout].Name];
            int timeout = frame - 2;
            int token = frame - 1;
            EmitFrameAllocation(arity, frame);
            for (int index = arity - 1; index >= 0; --index)
            {
                if (saved.TryGetValue(seed.Inputs[index].Name, out int slot))
                {
                    SaveOutgoingX(index, slot);
                }
            }

            if (self)
            {
                EmitReceiverSelf(0);
            }

            owner.Op(ReceiveMarkerReserve, YRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                self ? 0 : arity - 1,
                XRegisterTag,
                1
            );
            owner.EmitConstant(seed.Kind, 0);
            var at = EmitBranchCall(seed.Monitor with { Module = ErlangModuleNames.Module }, location);
            owner.EmitClosureAllocation(captures.Count, 1, 1);
            var prior = variables;
            var previous = entryCaptureOrder;
            try
            {
                variables = saved;
                entryCaptureOrder = order;
                EmitGeneralClosure(
                    seed.Closure,
                    heapChecked: true,
                    destination: 1,
                    x0Capture: seed.Reference
                );
            }
            finally
            {
                variables = prior;
                entryCaptureOrder = previous;
            }

            owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            if (oldTimeout != timeout)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    oldTimeout,
                    YRegisterTag,
                    timeout
                );
            }
            SaveOutgoingX(0, token);
            EmitRangeTrim(frame - 2, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(seed.Spawn with { Module = ErlangModuleNames.Module }, at);
            ReloadOutgoingY(0, 2);
            owner.EmitConstant(seed.Reason, 3);
            ReloadOutgoingY(1, 1);
            EmitBranchTail(seed.Transfer, 2, at);

            return true;
        }

        private sealed record SignalChoice(
            Atom ShortTag,
            Atom LongTag,
            Atom Kind,
            Atom Sentinel,
            Expr.Call OnSignal,
            Term Closed,
            Expr.Call Cleanup,
            Term Options,
            Expr.Call Finish,
            Expr.Call Expire,
            Term TimeoutOptions,
            Expr.Call OnTimeout,
            Term Late
        );

        private SignalChoice? ReadSignalChoice(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || !CanEmitClosedTryTuple(function)
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable pid, Erlang.Pattern.Variable reference,
                        Erlang.Pattern.Variable limit, Erlang.Pattern.Variable reason],
                        Body: Expr.Receive
                        {
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom shortTag },
                                Erlang.Pattern.Variable child, Erlang.Pattern.Variable payload]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Binary
                                    {
                                        Operator: ErlangOperators.OrElse, Left: Expr.Binary
                                        {
                                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                            Left: Expr.Literal { Value: Atom sentinel }, Right: Expr.Variable time
                                        },
                                        Right: Expr.Call cleanup
                                    }, Expr.Call finish]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom longTag },
                                Erlang.Pattern.Variable refTest, Erlang.Pattern.Literal { Value: Atom kind }, var discard, var ignored]
                                }],
                                Body: Expr.Call signal
                            }
                        ],
                            Timeout: Expr.Variable timeout, After: Expr.Sequence { Items: [Expr.Call expire, Expr.Call expired] }
                        }
                    }]
                || !DistinctBindings(
                    pid,
                    reference,
                    limit,
                    reason,
                    payload
                )
                || child.Name != pid.Name || time.Name != limit.Name || timeout.Name != limit.Name || refTest.Name != reference.Name
                || !IsEffectWildcard(discard) || !IsEffectWildcard(ignored)
                || !MatchesVariables(
                    finish.Arguments,
                    reference,
                    payload,
                    reason
                ) || !HasOrdinaryClosedTryTarget(finish)
                || !ReadCleanup(cleanup, reference.Name, out var options) || !ReadCleanup(expire, reference.Name, out var timeoutOptions)
                || !ReadRelay(
                    signal,
                    pid.Name,
                    reference.Name,
                    out var closed
                )
                || !ReadRelay(
                    expired,
                    pid.Name,
                    reference.Name,
                    out var late
                ))
            {
                return null;
            }

            return new SignalChoice(
                shortTag,
                longTag,
                kind,
                sentinel,
                signal,
                closed,
                cleanup,
                options,
                finish,
                expire,
                timeoutOptions,
                expired,
                late
            );

            bool ReadCleanup(Expr.Call call, string token, out Term value)
            {
                value = null!;

                return call is
                {
                    DynamicRemote: false, Function: AutoImportNames.Demonitor,
                    Arguments: [Expr.Variable matched, var literal]
                }
                    && matched.Name == token && owner.ResolvesErlangBif(call) && TryFoldSourceConstant(literal, out value);
            }

            bool ReadRelay(
                Expr.Call call,
                string process,
                string token,
                out Term value
            )
            {
                value = null!;

                return call.Arguments is [Expr.Variable processArg, Expr.Variable refArg, Expr.Literal literal]
                    && processArg.Name == process && refArg.Name == token && HasOrdinaryClosedTryTarget(call)
                    && (value = literal.Value) is not null;
            }
        }

        private bool TryEmitSignalChoice(FunctionDefinition function)
        {
            if (function.Arity != 4 || ReadSignalChoice(function) is not { } row
                || !HasSignalOrigins(function, row))
            {
                return false;
            }

            int scan = Label();
            int signal = Label();
            int reply = Label();
            int cleanup = Label();
            int done = Label();
            int skip = Label();
            int wait = Label();
            EmitBranchFrame(4, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(3, reply), (5, signal)]);

            // The longer arm forwards the reference. It cannot clear its marker here.
            Mark(signal);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomTest(1, row.LongTag.Name, skip);
            owner.EmitAtomTest(0, row.Kind.Name, skip);
            TestIdentity(2, ReferenceTypeBits);
            owner.instructions.WriteByte(RemoveMessage);
            Relay(row.OnSignal, row.Closed, 4);

            // This arm accepts a PID independently of the reference, so no
            // marker may be used at loop entry. Both cleanup paths retire it.
            Mark(reply);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, row.ShortTag.Name, skip);
            TestIdentity(3, PidTypeBits);
            SaveOutgoingX(0, 3);
            owner.instructions.WriteByte(RemoveMessage);
            owner.Op(ExactEqualTest, LabelTag, cleanup);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(row.Sentinel);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 2);
            JumpTo(done);
            Mark(cleanup);
            owner.EmitConstant(row.Options, 1);
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(2, 0);
            EmitBranchCall(row.Cleanup with { Module = ErlangModuleNames.Module }, location);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 2);
            Mark(done);
            owner.EmitTuplePart(
                3,
                2,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 0);
            EmitBranchTail(row.Finish, 4, location);

            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.Operand(YRegisterTag, 1);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(row.TimeoutOptions, 1);
            EmitRangeTrim(2, 2);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(row.Expire with { Module = ErlangModuleNames.Module }, location);
            Relay(row.OnTimeout, row.Late, 2);

            return true;

            void TestIdentity(int slot, int type)
            {
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 2);
                owner.EmitTypedRegister(slot, type, registerTag: YRegisterTag);
            }

            void Relay(Expr.Call call, Term status, int frame)
            {
                ReloadOutgoingY(frame - 2, 1);
                owner.EmitConstant(status, 2);
                ReloadOutgoingY(frame - 1, 0);
                EmitBranchTail(call, frame, location);
            }
        }

        private bool TryEmitCorrelatedPairResult(FunctionDefinition function)
        {
            if (function.Arity != 3 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable token,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable item] }, var discarded],
                    Body: Expr.Variable output
                },
                {
                    Guard: null, Patterns: [var any, Erlang.Pattern.Variable value, Erlang.Pattern.Literal { Value: Atom choice }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom first }, Expr.Variable selected] }
                },
                {
                    Guard: null, Patterns: [var unused, var ignored, Erlang.Pattern.Variable other],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom second }, Expr.Variable fallback] }
                }
                ] || !IndependentVariables([discarded], token, item) || !IsEffectWildcard(any) || !IsEffectWildcard(unused)
                || !IsEffectWildcard(ignored) || !DistinctBindings(token, item)
                || token.Name != key.Name || item.Name != output.Name || value.Name != selected.Name || fallback.Name != other.Name
                || !HasOnlyLocalCalls(
                    function,
                    3,
                    (caller, site) => caller.Arity == 4
                    && ReadSignalChoice(caller) is { } row && ReferenceEquals(row.Finish, site)
                    && row.Closed is Atom && row.Late is Atom && HasSignalOrigins(caller, row)
                ))
            {
                return false;
            }

            int alternate = Label();
            int last = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                alternate
            );
            owner.EmitTuplePart(1, 0, 3);
            owner.Op(ExactEqualTest, LabelTag, alternate);
            owner.Operand(XRegisterTag, 3);
            owner.EmitTypedRegister(0, ReferenceTypeBits);
            owner.EmitTuplePart(1, 1, 0);
            owner.instructions.WriteByte(Return);
            Mark(alternate);
            owner.EmitAtomTest(
                2,
                choice.Name,
                last,
                AtomTypeBits
            );
            EmitOwnedRecordHeap(3, 2);
            EmitMessagePair(
                first,
                XRegisterTag,
                1,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(last);
            EmitOwnedRecordHeap(3, 3);
            EmitMessagePair(
                second,
                XRegisterTag,
                2,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitCapturedPairExit(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || recursiveClosure is not { SelfName: null, GuardFailure: null }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable argument, Erlang.Pattern.Variable token],
                        Body: Expr.Sequence
                        {
                            Items: [.., Expr.Call { Arguments: [Expr.Literal key, Expr.Variable value] } effect,
                        Expr.Call
                            {
                                Arguments: [Expr.Tuple
                                {
                                    Items: [Expr.Variable first,
                            Expr.Apply { Function: Expr.Variable fun, Arguments.Count: 0 } invoke]
                                }]
                            } finish]
                        } body
                    }]
                || body.Items.Count < 3 || !DistinctBindings(callback, argument, token) || value.Name != argument.Name
                || first.Name != token.Name || fun.Name != callback.Name || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _, allowControlTransfer: true)
                || body.Items.SkipLast(2).Any(item => item is not Expr.Call { Arguments.Count: 0 } call
                    || !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            // All captures survive the prefix. Each outgoing argument frees
            // the high slot for the single value that crosses the next call.
            EmitBranchFrame(3, 0);
            var at = location;
            foreach (var call in body.Items.SkipLast(2).Cast<Expr.Call>())
            {
                at = EmitBranchCall(call, at);
            }

            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(effect, at);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            owner.EmitArithmeticLine(invoke.SourceLine, ref at);
            owner.Op(CallFun, BeamWire.UnsignedTag, 0);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(finish, 1, at);

            return true;
        }

        private bool TryEmitMonitorResult(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !owner.ReceiveOptimizationEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses.Count is not (1 or 2) || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: var parameters, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [var unused, Erlang.Pattern.Variable reference] },
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.SpawnMonitor, Arguments: [
                                Expr.Fun { SelfName: null, Clauses: [{ Patterns: [], Guard: null }] } closure]
                            } spawn
                        },
                        Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable token,
                                Erlang.Pattern.Literal { Value: Atom kind }, var ignored,
                                Erlang.Pattern.Variable payload]
                                    }], Body: Expr.Variable returned
                                }
                        ]
                        }
                    ]
                    }
                }
                || !IsEffectWildcard(unused) || !IsEffectWildcard(ignored) || !owner.ResolvesErlangBif(spawn)
                || token.Name != reference.Name || returned.Name != payload.Name
                || parameters.Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var inputs = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, reference, payload]))
            {
                return false;
            }

            if (function.Clauses.Count == 2)
            {
                var first = function.Clauses[0];
                if (first.Guard is not null || first.Body is not Expr.Call tail || !HasOrdinaryClosedTryTarget(tail)
                    || first.Patterns.Count(p => p is AliasPattern) != 1)
                {
                    return false;
                }

                int index = Array.FindIndex(first.Patterns.ToArray(), p => p is AliasPattern);
                if (!TryReadPatternAlias((AliasPattern)first.Patterns[index], out var value, out var test)
                    || test is not Erlang.Pattern.Literal { Value: Atom key })
                {
                    return false;
                }

                var names = first.Patterns.Select((p, i) => i == index ? value : p).OfType<Erlang.Pattern.Variable>().ToArray();
                if (names.Length != inputs.Length || !DistinctBindings(names) || !MatchesVariables(tail.Arguments, names))
                {
                    return false;
                }

                int fallback = Label();
                owner.EmitAtomTest(index, key.Name, fallback);
                EmitPreparedTail(tail, location);
                Mark(fallback);
            }

            var registers = inputs.Select((input, index) => (input.Name, index))
                .ToDictionary(item => item.Name, item => item.index, StringComparer.Ordinal);
            var bindings = inputs.ToDictionary(input => input.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            int words = ClosureCaptures.Capture(closure, bindings).Count;
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(words, inputs.Length, 1);
            EmitFrameInitialization(0, 1);
            EmitMonitorClosure(closure, registers);

            // Every successful path must compare the reference returned
            // by spawn_monitor. Unrelated messages stay in the mailbox.
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 1);
            EmitBranchCall(spawn with { Module = ErlangModuleNames.Module }, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            owner.Op(ReceiveMarkerBind, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Op(ReceiveMarkerUse, YRegisterTag, 0);
            int scan = Label();
            int skip = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                5,
                tag,
                skip
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitAtomTest(2, kind.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(0, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.EmitTuplePart(0, 4, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(2);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }

        private void EmitMonitorClosure(Expr.Fun closure, Dictionary<string, int> registers)
        {
            var previous = entryCaptureOrder;
            try
            {
                entryCaptureOrder = registers;
                EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
            }
            finally
            {
                entryCaptureOrder = previous;
            }
        }

        // A result fed back through a private loop is confined to the
        // two input atoms only if every seed and every back edge is closed.
        private bool HasClosedModeInputs(FunctionDefinition function, Atom direct, Atom spawned)
        {
            bool IsSeed(Expr value) =>
                value is Expr.Literal { Value: Atom key } && (key.Equals(direct) || key.Equals(spawned));

            return HasOnlyLocalCalls(
                function,
                2,
                (caller, site) =>
            {
                if (IsSeed(site.Arguments[0]))
                {
                    return true;
                }
                if (site.Arguments[0] is not Expr.Variable passed || caller.Clauses is not [
                    { Patterns: [Erlang.Pattern.Variable mode, ..], Body: Expr.Receive loop }]
                    || IsWildcard(mode) || passed.Name != mode.Name || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }

                // Do not infer a parameter across a shadowing fun or a
                // comprehension. The call must bind the next mode directly.
                var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
                foreach (var row in loop.Clauses)
                {
                    if (row.Body is Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call update },
                        Expr.Call { Arguments: [Expr.Variable carried, ..] } recurse]
                        }
                        && !update.DynamicRemote && update.Module is null && update.Function == function.Name
                        && update.Arguments is [Expr.Variable current, _] && current.Name == mode.Name
                        && next.Name == carried.Name && !IsWildcard(next))
                    {
                        edges.Add(update);
                        edges.Add(recurse);
                    }
                    if (row.Body is Expr.Call { Arguments: [Expr.Variable kept, ..] } forward && kept.Name == mode.Name)
                    {
                        edges.Add(forward);
                    }
                }
                if (!edges.Contains(site))
                {
                    return false;
                }

                bool seeded = false;
                bool closed = HasOnlyLocalCalls(
                    caller,
                    caller.Arity,
                    (source, input) =>
                {
                    if (IsSeed(input.Arguments[0]))
                    {
                        seeded = true;

                        return true;
                    }

                    return ReferenceEquals(source, caller) && edges.Contains(input);
                }
                );

                return seeded && closed;
            }
            );
        }

        private bool TryEmitTimedMonitorChoice(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !owner.ReceiveOptimizationEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Literal { Value: Atom direct }, Erlang.Pattern.Variable plain],
                    Body: Expr.Sequence { Items: [Expr.Call immediate, Expr.Literal returned] }
                },
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable pid, Erlang.Pattern.Variable reference] },
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.SpawnMonitor,
                                Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns: [], Guard: null }] } closure]
                            } spawn
                        },
                            Expr.Receive
                        {
                            Timeout: Expr.Literal { Value: Integer timeout },
                            After: Expr.Sequence
                            {
                                Items: [
                                    Expr.Call
                                {
                                    DynamicRemote: false, Function: AutoImportNames.Exit,
                                    Arguments: [Expr.Variable target, Expr.Literal reason]
                                } expire,
                                    Expr.Receive { Timeout: null, After: null } resumed]
                            }
                        } initial]
                    }
                }]
                || !TryReadPatternAlias(alias, out var mode, out var shape)
                || shape is not Erlang.Pattern.Literal { Value: Atom spawned } || direct.Equals(spawned)
                || !direct.Equals(returned.Value) || IsWildcard(plain) || !MatchesVariables(immediate.Arguments, plain)
                || !HasOrdinaryClosedTryTarget(immediate) || target.Name != pid.Name
                || !DistinctBindings(
                    mode,
                    input,
                    pid,
                    reference
                )
                || !owner.ResolvesErlangBif(spawn) || !owner.ResolvesErlangBif(expire)
                || !HasClosureInputs(closure, [mode, input], input) || timeout.Value < 0 || timeout.Value > uint.MaxValue
                || ReadScan(initial, false) is not { } first || ReadScan(resumed, true) is not { } second
                || !HasClosedModeInputs(function, direct, spawned))
            {
                return false;
            }

            int alternate = Label();
            bool directFirst = CompareAtoms(direct, spawned) > 0;
            EmitColumnComparison(0, directFirst ? direct : spawned, alternate);
            if (directFirst)
            {
                EmitImmediate();
                Mark(alternate);
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 5);
            owner.EmitClosureHeap(1, 2, 1);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            EmitMonitorClosure(closure, new Dictionary<string, int>(StringComparer.Ordinal) { [input.Name] = 1 });
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 2);
            var at = EmitBranchCall(spawn with { Module = ErlangModuleNames.Module }, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                1
            );
            SaveOutgoingX(0, 0);
            owner.Op(ReceiveMarkerBind, YRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            int shared = Label();
            EmitScan(first, false, at);
            // The pid projection is only live on timeout. The reference
            // survives exit/2 and anchors both mailbox searches.
            owner.EmitTuplePart(
                0,
                0,
                0,
                YRegisterTag
            );
            owner.EmitConstant(reason.Value, 1);
            owner.EmitSlotKills([0, 2]);
            at = EmitBranchCall(expire with { Module = ErlangModuleNames.Module }, at);
            EmitScan(second, true, at);
            if (!directFirst)
            {
                Mark(alternate);
                EmitImmediate();
            }

            return true;

            void EmitImmediate()
            {
                EmitFrameAllocation(2, 0);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(immediate, location);
                owner.EmitConstant(direct, 0);
                owner.EmitFrameReturn(0);
            }

            (Atom Tag, Atom Reason, Expr.Call Effect)? ReadScan(Expr.Receive receive, bool final)
            {
                if (receive.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable token, var x, var y,
                            Erlang.Pattern.Literal { Value: Atom accepted }]
                        }], Body: Expr.Variable success
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal same, Erlang.Pattern.Variable other, var a, var b, var ignored]
                        }],
                        Body: Expr.Sequence { Items: [Expr.Call effect, var result] }
                    }]
                    || !same.Value.Equals(tag) || token.Name != reference.Name || other.Name != reference.Name
                    || !IsEffectWildcard(x) || !IsEffectWildcard(y) || !IsEffectWildcard(a) || !IsEffectWildcard(b)
                    || !IndependentVariables(
                        [ignored],
                        mode,
                        input,
                        pid,
                        reference
                    )
                    || success.Name != mode.Name || !MatchesVariables(effect.Arguments, input) || !HasOrdinaryClosedTryTarget(effect)
                    || (final ? result is not Expr.Literal literal || !literal.Value.Equals(direct)
                        : result is not Expr.Variable kept || kept.Name != mode.Name))
                {
                    return null;
                }

                return (tag, accepted, effect);
            }

            void EmitScan((Atom Tag, Atom Reason, Expr.Call Effect) plan, bool final, BeamSourceLocation previous)
            {
                int scan = Label();
                int other = Label();
                int skip = Label();
                int wait = Label();
                owner.Op(ReceiveMarkerUse, YRegisterTag, 1);
                Mark(scan);
                owner.Op(LoopReceive, LabelTag, wait);
                owner.Operand(XRegisterTag, 0);
                EmitDetailRecordTest(
                    0,
                    5,
                    plan.Tag,
                    skip
                );
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitTuplePart(0, 4, 0);
                EmitColumnComparison(0, plan.Reason, other);
                CompareReference(skip);
                if (final)
                {
                    Mark(shared);
                    Accept();
                    ReloadOutgoingY(4, 0);
                    owner.EmitFrameReturn(5);
                }
                else
                {
                    JumpTo(shared);
                }

                Mark(other);
                CompareReference(skip);
                Accept();
                ReloadOutgoingY(3, 0);
                int remaining = final ? 0 : 1;
                EmitRangeTrim(5 - remaining, remaining);
                EmitBranchCall(plan.Effect, previous);
                if (final)
                {
                    owner.EmitConstant(direct, 0);
                }
                else
                {
                    ReloadOutgoingY(0, 0);
                }
                owner.EmitFrameReturn(remaining);
                Mark(skip);
                owner.Op(LoopReceiveEnd, LabelTag, scan);
                Mark(wait);
                if (final)
                {
                    owner.Op(Wait, LabelTag, scan);

                    return;
                }

                owner.Op(WaitTimeout, LabelTag, scan);
                owner.LiteralOperand(timeout);
                owner.instructions.WriteByte(ReceiveTimeout);
            }

            void CompareReference(int skip)
            {
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTypedRegister(1, ReferenceTypeBits, registerTag: YRegisterTag);
            }

            void Accept()
            {
                owner.Op(ReceiveMarkerClear, YRegisterTag, 1);
                owner.instructions.WriteByte(RemoveMessage);
            }
        }

        private bool TryEmitMonitorReplies(FunctionDefinition function)
        {
            if (TryEmitTimedMonitorChoice(function) || TryEmitCapturedPairExit(function) || TryEmitMonitorResult(function) || TryEmitSignalOrigin(function)
                || TryEmitSignalChoice(function) || TryEmitCorrelatedPairResult(function))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || !owner.ReceiveOptimizationEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Clauses is not [
                    {
                        Guard: null, Patterns: var parameters, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match first, var second, Expr.Receive receive]
                        }
                    }]
                || parameters.Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            if (parameters is [Erlang.Pattern.Variable receiver]
                && first is
                {
                    Pattern: Erlang.Pattern.Variable refVar, Value: Expr.Call
                    {
                        Function: AutoImportNames.Monitor,
                        Arguments: [Expr.Literal { Value: Atom kind }, Expr.Variable target]
                    } monitor
                }
                && second is Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable to,
                    Right: Expr.Tuple { Items: [Expr.Literal key, Expr.Call who] }
                } send
                && DistinctBindings(receiver, refVar) && target.Name == receiver.Name && to.Name == receiver.Name
                && IsReceiverSelf(who) && owner.ResolvesErlangBif(monitor)
                && ReadMonitorReply(
                    receive,
                    refVar,
                    null,
                    [receiver, refVar]
                ) is { } ordinary)
            {
                EmitFrameAllocation(1, 2);
                SaveOutgoingX(0, 1);
                owner.Op(ReceiveMarkerReserve, YRegisterTag, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(kind, 0);
                var at = EmitBranchCall(monitor with { Module = ErlangModuleNames.Module }, location);
                EmitOwnedRecordHeap(3, 1);
                EmitReceiverSelf(1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(key.Value);
                owner.Operand(XRegisterTag, 1);
                owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitSlotKills([0]);
                EmitMessageSource(send, at);
                EmitMonitorReply(ordinary);

                return true;
            }

            var inputs = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (first is not { Pattern: Erlang.Pattern.Variable parent, Value: Expr.Call self }
                || !IsReceiverSelf(self) || second is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable child, Erlang.Pattern.Variable reference] },
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.SpawnMonitor, Arguments: [Expr.Fun
                        {
                            SelfName: null,
                            Clauses: [{ Patterns: [], Guard: null, Body: Expr.Call consumer }]
                        } closure]
                    } spawn
                }
                || !DistinctBindings([.. inputs, parent, child, reference])
                || !MatchesVariables(consumer.Arguments, [parent, .. inputs])
                || !TryResolveOrdinaryCallTarget(consumer, out _) || !owner.ResolvesErlangBif(spawn)
                || ReadMonitorReply(
                    receive,
                    reference,
                    child,
                    [.. inputs, parent, child, reference]
                ) is not { } monitored)
            {
                return false;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 3);
            owner.EmitClosureHeap(inputs.Length + 1, inputs.Length, 1);
            EmitFrameInitialization(0, 2);
            EmitReceiverSelf(inputs.Length);
            var registers = inputs.Append(parent).Select((v, i) => (v.Name, i))
                .ToDictionary(pair => pair.Name, pair => pair.i, StringComparer.Ordinal);
            EmitMonitorClosure(closure, registers);

            owner.Op(ReceiveMarkerReserve, YRegisterTag, 2);
            EmitBranchCall(spawn with { Module = ErlangModuleNames.Module }, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            owner.Op(ReceiveMarkerBind, YRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            EmitMonitorReply(monitored);

            return true;
        }
    }
}
