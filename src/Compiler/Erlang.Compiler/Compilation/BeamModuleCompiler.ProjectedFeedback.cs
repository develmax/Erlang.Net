using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A tuple-wrapped cons with an existing record field as its tail.
        // The final dynamic operand may be a saved argument or a call result.
        private sealed record ProjectedFeedback(
            Atom Outer,
            Expr.RecordAccess Field,
            Term? Constant,
            Atom? Key,
            Term[]? Prefix,
            Expr.Call? Producer
        );

        private ProjectedFeedback? ReadProjectedFeedback(
            Expr expression,
            Erlang.Pattern.Variable record,
            Erlang.Pattern.Variable? variable,
            bool compute
        )
        {
            if (expression is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom outer }, Expr.List
                    {
                        Items: [var entry], Tail: Expr.RecordAccess { Value: Expr.Variable input } access
                    }]
                }
                || input.Name != record.Name)
            {
                return null;
            }

            if (variable is null)
            {
                return TryFoldSourceConstant(entry, out var constant) ? new(
                    outer,
                    access,
                    constant,
                    null,
                    null,
                    null
                ) : null;
            }

            if (entry is not Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, var dynamicValue] })
            {
                return null;
            }

            Term[]? prefix = null;
            if (dynamicValue is Expr.Tuple { Items.Count: > 0 } tuple)
            {
                prefix = new Term[tuple.Items.Count - 1];
                for (int i = 0; i < prefix.Length; i++)
                {
                    if (!TryFoldSourceConstant(tuple.Items[i], out var item))
                    {
                        return null;
                    }

                    prefix[i] = item;
                }

                dynamicValue = tuple.Items[^1];
            }

            if (compute)
            {
                return dynamicValue is Expr.Call call && MatchesVariables(call.Arguments, variable)
                    && TryResolveOrdinaryCallTarget(call, out var target)
                    ? new(
                        outer,
                        access,
                        null,
                        key,
                        prefix,
                        call with { Module = target }
                    ) : null;
            }

            return dynamicValue is Expr.Variable value && value.Name == variable.Name
                ? new(
                    outer,
                    access,
                    null,
                    key,
                    prefix,
                    null
                ) : null;
        }

        private void EmitProjectedFeedback(
            ProjectedFeedback plan,
            int record,
            int frame,
            int? variable = null
        )
        {
            int words = 3 + ConsHeapWords + (plan.Key is null ? 0 : 3) + (plan.Prefix is { } terms ? terms.Length + 2 : 0);
            bool returned = plan.Producer is not null;
            int result = returned ? 0 : 1;
            int tail = returned ? 1 : 0;
            EmitOwnedRecordHeap(words, returned ? 1 : 0);
            EmitSavedRecordField(record, plan.Field.Index, tail);
            if (plan.Key is { } key)
            {
                int register = returned ? 0 : variable!.Value;
                int kind = returned ? XRegisterTag : YRegisterTag;
                if (plan.Prefix is { } prefix)
                {
                    owner.EmitTupleHeader(XRegisterTag, prefix.Length + 1, result);
                    foreach (var literal in prefix)
                    {
                        owner.LiteralOperand(literal);
                    }

                    owner.Operand(kind, register);
                    kind = XRegisterTag;
                    register = result;
                }

                owner.EmitTupleHeader(XRegisterTag, 2, result);
                owner.LiteralOperand(key);
                owner.Operand(kind, register);
                EmitBranchCons(() => owner.Operand(XRegisterTag, result), tail, 0);
            }
            else
            {
                EmitBranchCons(() => owner.LiteralOperand(plan.Constant!), tail, 0);
            }

            EmitWrappingPair(plan.Outer, 0);
            owner.EmitFrameReturn(frame);
        }

        private sealed record FeedbackEffect(Expr.Call Call, Term First, Term Second);

        private FeedbackEffect? ReadFeedbackEffect(Expr expression)
        {
            if (expression is not Expr.Call { DynamicRemote: false, Arguments: [var a, var b] } call
                || !TryFoldSourceConstant(a, out var first) || !TryFoldSourceConstant(b, out var second))
            {
                return null;
            }

            if (call.Function == AutoImportNames.ProcessFlag && owner.ResolvesErlangBif(call))
            {
                return new(call with { Module = ErlangModuleNames.Module }, first, second);
            }

            return TryResolveOrdinaryCallTarget(call, out var module) ? new(call with { Module = module }, first, second) : null;
        }

        private BeamSourceLocation EmitFeedbackEffect(FeedbackEffect effect, BeamSourceLocation at, Action? compact = null)
        {
            owner.EmitConstant(effect.Second, 1);
            compact?.Invoke();
            owner.EmitConstant(effect.First, 0);

            return EmitBranchCall(effect.Call, at);
        }

        private Expr.Call? ReadIgnoredFeedbackCall(Expr expression, Erlang.Pattern.Variable input)
        {
            if (expression is not Expr.Catch { Operand: Expr.Call { DynamicRemote: false } call }
                || !MatchesVariables(call.Arguments, input))
            {
                return null;
            }

            if (call.Function == AutoImportNames.PortClose && owner.ResolvesErlangBif(call))
            {
                return call with { Module = ErlangModuleNames.Module };
            }

            return TryResolveOrdinaryCallTarget(call, out var module) ? call with { Module = module } : null;
        }

        private void EmitIgnoredFeedbackCall(
            Expr.Call call,
            int token,
            int? source,
            int handler,
            int join,
            int[]? kills = null
        )
        {
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            if (source is int input)
            {
                ReloadOutgoingY(input, 0);
            }

            if (kills is { Length: > 0 })
            {
                owner.EmitSlotKills(kills);
            }

            EmitBranchCall(call, location);
            owner.Op(TryEnd, YRegisterTag, token);
            JumpTo(join);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            Mark(join);
        }

        private bool TryEmitPortStream(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable firstPort, AliasPattern alias, var skipA, var skipB,
                        Erlang.Pattern.Variable initial, var skipC],
                    Body: Expr.Sequence { Items: [var firstCatch, var firstEffect, var firstReturn] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable port, Erlang.Pattern.Variable record, Erlang.Pattern.Variable body,
                        Erlang.Pattern.Variable delay, Erlang.Pattern.Variable size, Erlang.Pattern.Variable option],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call send,
                        Expr.Receive
                        {
                            Timeout: Expr.Variable timeout, After: Expr.Sequence
                            {
                                Items: [var lastCatch, var lastEffect, var lastReturn]
                            }, Clauses: [
                            {
                                Guard: { } payloadGuard, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable input,
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom dataTag }, Erlang.Pattern.Variable chunk] }]
                                }],
                                Body: Expr.Call
                                {
                                    Arguments: [_, _, _, _, Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Variable previous, Right: Expr.Call length
                                    }, _]
                                } next
                            },
                            {
                                Guard: { } completeGuard, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom signal },
                                    Erlang.Pattern.Variable completePort, Erlang.Pattern.Literal marker]
                                }],
                                Body: Expr.Sequence { Items: [Expr.Call finish, var doneEffect, var doneReturn] }
                            },
                            {
                                Guard: { } failGuard, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom same },
                                    Erlang.Pattern.Variable failedPort, Erlang.Pattern.Variable why]
                                }],
                                Body: Expr.Sequence { Items: [var failedEffect, var failedReturn] }
                            },
                            var peer]
                        }]
                    }
                }]
                || !TryReadPatternAlias(alias, out var firstRecord, out var shape)
                || shape is not Erlang.Pattern.Tuple tuple || !ReadOnlyField(tuple, out int field, out Atom tag)
                || ReadClosedListTree(tuple.Items[field]) is not { } key
                || !HasUnconditionalParameters(function.Clauses[0] with
                {
                    Patterns = [firstPort, firstRecord, skipA, skipB, initial, skipC]
                })
                || !DistinctBindings(firstPort, firstRecord, initial)
                || ReadIgnoredFeedbackCall(firstCatch, firstPort) is not { } close
                || ReadFeedbackEffect(firstEffect) is not { } begin
                || ReadProjectedFeedback(
                    firstReturn,
                    firstRecord,
                    initial,
                    false
                ) is not { } early
                || !MatchesVariables(
                    send.Arguments,
                    record,
                    body,
                    option
                ) || !TryResolveOrdinaryCallTarget(send, out var sendModule)
                || !MatchesVariables(finish.Arguments, record, option) || !TryResolveOrdinaryCallTarget(finish, out var finishModule)
                || delay.Name != timeout.Name || input.Name != port.Name || completePort.Name != port.Name
                || failedPort.Name != port.Name || signal.Name != same.Name || previous.Name != size.Name
                || !IsDirectStateBif(completeGuard, AutoImportNames.IsPort, port.Name)
                || !IsDirectStateBif(failGuard, AutoImportNames.IsPort, port.Name)
                || PredicateConjuncts(payloadGuard).ToArray() is not [var portTest, var binaryTest]
                || !IsDirectStateBif(portTest, AutoImportNames.IsPort, port.Name)
                || !IsDirectStateBif(binaryTest, AutoImportNames.IsBinary, chunk.Name)
                || !IsDirectStateBif(length, AutoImportNames.ByteSize, chunk.Name)
                || !HasOrdinaryClosedTryTarget(next) || next.Function != function.Name
                || !MatchesVariables(
                    next.Arguments.Take(4).Append(next.Arguments[^1]).ToArray(),
                    port,
                    record,
                    chunk,
                    delay,
                    option
                )
                || ReadIgnoredFeedbackCall(lastCatch, port) is not { } cancel
                || ReadFeedbackEffect(doneEffect) is not { } complete || ReadFeedbackEffect(lastEffect) is not { } expire
                || ReadFeedbackEffect(failedEffect) is not { } failure
                || ReadProjectedFeedback(
                    doneReturn,
                    record,
                    size,
                    false
                ) is not { } done
                || ReadProjectedFeedback(
                    lastReturn,
                    record,
                    size,
                    false
                ) is not { } expired
                || ReadProjectedFeedback(
                    failedReturn,
                    record,
                    why,
                    true
                ) is not { } error)
            {
                return false;
            }

            Erlang.Pattern.Variable[] inputs = [port, record, body, delay, size, option];
            bool seeded = false;
            if (!DistinctBindings([.. inputs, chunk]) || !DistinctBindings([.. inputs, why])
                || ReadPeerExit(peer, inputs) is not { } linked || linked.Tag.Name != signal.Name
                || new[] { early, done, expired, error }.Any(plan => plan.Field.Name != tag.Name || plan.Field.Arity != tuple.Items.Count)
                || !ProvesForwardedRecord(function, 1, early.Field)
                || !ProvesGuardedArgument(function, 0, AutoImportNames.IsPort)
                || !HasOnlyLocalCalls(function, function.Arity, IsSizeSource) || !seeded)
            {
                return false;
            }

            bool IsSizeSource(FunctionDefinition _, Expr.Call call)
            {
                if (ReferenceEquals(call, next))
                {
                    return true;
                }

                if (call.Arguments[4] is Expr.Call
                    {
                        Function: AutoImportNames.ByteSize, DynamicRemote: false,
                        Arguments.Count: 1
                    } seed && owner.ResolvesErlangBif(seed))
                {
                    seeded = true;

                    return true;
                }

                return false;
            }

            int protectedEnd = Label();
            int join = Label();
            int receive = Label();
            int loop = Label();
            int triple = Label();
            int abnormal = Label();
            int pid = Label();
            int pair = Label();
            int skip = Label();
            int wait = Label();
            int timeoutCatch = Label();
            int timeoutJoin = Label();
            owner.EmitTuplePart(1, field, 6);
            owner.Op(ExactEqualTest, LabelTag, receive);
            owner.Operand(XRegisterTag, 6);
            owner.LiteralOperand(key);
            EmitFrameAllocation(5, 3);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(1, 1);
            EmitIgnoredFeedbackCall(
                close,
                2,
                null,
                protectedEnd,
                join
            );
            EmitFeedbackEffect(begin, location);
            EmitProjectedFeedback(
                early,
                1,
                3,
                0
            );

            Mark(receive);
            EmitFrameAllocation(6, 5);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            SaveOutgoingX(3, 4);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                2
            );
            EmitBranchCall(send with { Module = sendModule }, location);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitPortEnvelope(
                skip,
                pair,
                triple,
                signal
            );
            owner.Op(ExactEqualTest, LabelTag, abnormal);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            EmitPortComparison(2, 3, pid);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 2);
            ReloadOutgoingY(0, 0);
            var completed = EmitBranchCall(finish with { Module = finishModule }, location);
            EmitFeedbackEffect(complete, completed);
            EmitProjectedFeedback(
                done,
                0,
                2,
                1
            );

            Mark(abnormal);
            EmitPortComparison(2, 3, pid);
            SaveOutgoingX(0, 4);
            owner.instructions.WriteByte(RemoveMessage);
            var failed = EmitFeedbackEffect(failure, location, () =>
            {
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(3, 2);
            });
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(error.Producer!, failed);
            EmitProjectedFeedback(error, 0, 1);
            Mark(pid);
            EmitPeerExit(linked, skip, 5);
            EmitPortEnvelopePayload(skip, pair, dataTag);
            owner.EmitTuplePart(0, 1, 0);
            EmitPortComparison(1, 3, skip);
            owner.Op(IsBinary, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(RemoveMessage);
            EmitStateByteSize(
                length,
                0,
                1,
                1
            );
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2));
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                lower: 0,
                registerTag: YRegisterTag
            );
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                OtpSizeUpperBound
            );
            owner.Operand(XRegisterTag, 4);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 5);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(4, 3);
            ReloadOutgoingY(3, 0);
            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), location, 5);

            EmitPortWait(
                loop,
                skip,
                wait,
                4
            );
            EmitIgnoredFeedbackCall(
                cancel,
                4,
                3,
                timeoutCatch,
                timeoutJoin,
                [0, 3]
            );
            EmitFeedbackEffect(expire, location, () =>
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(2, 3);
            });
            EmitProjectedFeedback(
                expired,
                0,
                3,
                2
            );

            return true;
        }
    }
}
