using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCaughtRecordDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity is not (2 or 3)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable recipient, Erlang.Pattern.Variable parent, ..] and var parameters,
                        Body: Expr.Sequence
                        {
                            Items: [_, .., Expr.Case
                            {
                                Value: Expr.Catch { Operand: Expr.Call prepare },
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                                    }], Body: var success
                                },
                                _, _, ..
                            ] and var rows
                            } choice] and var steps
                        }
                    }]
                || !DistinctBindings(recipient, parent, payload) || ReadImmediateAction(prepare) is not { } create)
            {
                return false;
            }

            var prefix = new List<(ImmediateAction Stage, bool Self)>();
            foreach (var item in steps.SkipLast(1))
            {
                if (UnwrapWildcardMatch(item) is not Expr.Call call)
                {
                    return false;
                }
                if (call is
                    {
                        DynamicRemote: false, Function: AutoImportNames.ProcessFlag or AutoImportNames.Register
                    or AutoImportNames.Unregister
                    } && owner.ResolvesErlangBif(call))
                {
                    bool self = call.Arguments.LastOrDefault() is Expr.Call identity && IsReceiverSelf(identity);
                    if (ReadConstantArguments(call.Arguments.SkipLast(self ? 1 : 0)) is not { } args)
                    {
                        return false;
                    }
                    prefix.Add((new(call with
                    {
                        Module = ErlangModuleNames.Module
                    }, args), self));
                }
                else if (ReadImmediateAction(call) is { } action)
                {
                    prefix.Add((action, false));
                }
                else
                {
                    return false;
                }
            }

            EventRecord? record = null;
            if (function.Arity == 3)
            {
                record = ReadEventRecord(parameters[2]);
                if (record is not { Alias: { } root } || !DistinctBindings(
                    recipient,
                    parent,
                    payload,
                    root
                )
                    || record.Fields.Keys.Any(name => name == recipient.Name || name == parent.Name || name == payload.Name)
                    || !HasProvenRecordInput(
                        function,
                        2,
                        record.Tag.Name,
                        record.Count
                    ))
                {
                    return false;
                }
            }

            var accepted = record is null
                ? ReadSelfNotification(
                    success,
                    recipient,
                    parent,
                    payload
                )
                : ReadReplacementWait(
                    success,
                    recipient,
                    parent,
                    payload,
                    record
                );
            if (accepted is null)
            {
                return false;
            }

            var replies = new SortedDictionary<Atom, Action<BeamSourceLocation>>(MapKeyOrder);
            foreach (var row in rows.Skip(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] })
                {
                    return false;
                }

                var reply = record is null
                    ? ReadSelfNotification(
                        row.Body,
                        recipient,
                        parent,
                        null
                    )
                    : ReadUnchangedNotification(
                        row.Body,
                        recipient,
                        parent,
                        record.Alias!
                    );
                if (reply is null || !replies.TryAdd(key, reply))
                {
                    return false;
                }
            }

            // The catch token's slot becomes the result slot at catch_end.
            // In the update case the lower scratch slot holds the old field
            // across shutdown, leaving the replacement live for both exits.
            int handler = function.Arity + (record is null ? 0 : 1);
            int landing = Label();
            int select = Label();
            int failed = Label();
            EmitFrameAllocation(function.Arity, handler + 1);
            EmitFrameInitialization(handler, handler + 1, record is null ? null : 0);
            for (int i = function.Arity - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, handler - i - 1);
            }

            var at = location;
            foreach (var (stage, self) in prefix)
            {
                if (self)
                {
                    EmitReceiverSelf(stage.Values.Length);
                }
                at = EmitImmediateAction(stage, at);
            }
            owner.Op(CatchEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, landing);
            at = EmitImmediateAction(create, at);
            Mark(landing);
            owner.Op(CatchEnd, YRegisterTag, handler);
            SaveOutgoingX(0, handler);
            owner.Op(IsTuple, LabelTag, select);
            owner.Operand(YRegisterTag, handler);
            owner.Op(IsTaggedTuple, LabelTag, failed);
            owner.EmitTypedRegister(handler, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            accepted(at);
            Mark(select);
            var labels = replies.Reverse().Select(entry => (entry.Key, entry.Value, Target: Label())).ToArray();
            owner.Op(SelectValue, YRegisterTag, handler);
            owner.EmitMembershipSelectTable(failed, labels.Reverse().Select(row => ((Term)row.Key, row.Target)).ToArray());
            foreach (var branch in labels)
            {
                Mark(branch.Target);
                branch.Value(at);
            }

            Mark(failed);
            if (choice.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(choice.PreprocessorFile ?? location.File, choice.SourceLine));
            }
            owner.Op(CaseEnd, YRegisterTag, handler);

            return true;
        }

        private Action<BeamSourceLocation>? ReadSelfNotification(
            Expr body,
            Erlang.Pattern.Variable recipient,
            Erlang.Pattern.Variable parent,
            Erlang.Pattern.Variable? payload
        )
        {
            Term?[] fields = [];
            Expr.Call? tail = null;
            if (payload is not null)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [var message, Expr.Call
                        {
                            Arguments: [Expr.Variable caller, Expr.RecordConstruction { Wildcard: null } record]
                        } continuation]
                    } || caller.Name != parent.Name || !HasOrdinaryClosedTryTarget(continuation))
                {
                    return null;
                }

                var tuple = RecordExpressions.Create(record);
                fields = new Term?[tuple.Items.Count];
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    if (tuple.Items[i] is Expr.Variable data && data.Name == payload.Name)
                    {
                        continue;
                    }
                    if (!TryFoldSourceConstant(tuple.Items[i], out var constant))
                    {
                        return null;
                    }
                    fields[i] = constant;
                }
                if (!fields.Any(field => field is null))
                {
                    return null;
                }
                body = message;
                tail = continuation;
            }

            if (body is not Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable target,
                    Right: Expr.Tuple { Items: [Expr.Literal key, Expr.Call self] }
                } send || target.Name != recipient.Name || !IsReceiverSelf(self))
            {
                return null;
            }

            return at =>
            {
                EmitOwnedRecordHeap(3, 0);
                EmitReceiverSelf(0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(key.Value);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(1, 0);
                if (tail is not null)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 2);
                }
                EmitMessageSource(send, at);
                if (tail is null)
                {
                    owner.EmitFrameReturn(3);

                    return;
                }

                EmitOwnedRecordHeap(fields.Length + 1, 0);
                EmitSavedRecordField(1, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, fields.Length, 1);
                foreach (var field in fields)
                {
                    if (field is null)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.LiteralOperand(field);
                    }
                }
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(tail, 2, at);
            };
        }

        private Action<BeamSourceLocation>? ReadUnchangedNotification(
            Expr body,
            Erlang.Pattern.Variable recipient,
            Erlang.Pattern.Variable parent,
            Erlang.Pattern.Variable record
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: var message } send,
                        Expr.Call tail]
                } || recipient.Name != to.Name || !TryFoldSourceConstant(message, out var value)
                || !HasOrdinaryClosedTryTarget(tail) || !MatchesVariables(tail.Arguments, parent, record))
            {
                return null;
            }

            return at =>
            {
                owner.EmitConstant(value, 1);
                ReloadOutgoingY(3, 0);
                owner.EmitSlotKills([3]);
                EmitRangeTrim(1, 4);
                EmitMessageSource(send, at);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                EmitProtectedProjectionTail(tail, 4, at);
            };
        }

        private Action<BeamSourceLocation>? ReadReplacementWait(
            Expr body,
            Erlang.Pattern.Variable recipient,
            Erlang.Pattern.Variable parent,
            Erlang.Pattern.Variable payload,
            EventRecord record
        )
        {
            if (!owner.ReceiveOptimizationEnabled || body is not Expr.Sequence
                {
                    Items: [
                        var first,
                        Expr.Receive
                    {
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable expected,
                                            Erlang.Pattern.Variable extra]
                            }], Body: var received
                        }
                            ],
                        Timeout: Expr.Literal { Value: Integer delay }, After: { } expired
                    }
                    ]
                } || delay.Value <= 0 || delay.Value > uint.MaxValue
                || UnwrapWildcardMatch(first) is not Expr.Call { Arguments: [Expr.Variable oldField] } close
                || expected.Name != oldField.Name || !record.Fields.TryGetValue(expected.Name, out int oldIndex)
                || !HasOrdinaryClosedTryTarget(close) || record.Alias is not { } alias
                || !IsWildcard(extra) && (record.Fields.ContainsKey(extra.Name)
                    || !DistinctBindings(
                        extra,
                        recipient,
                        parent,
                        alias,
                        payload
                    ))
                || Plan(received) is not { } accepted || Plan(expired) is not { } timeout)
            {
                return null;
            }

            return at =>
            {
                EmitSavedTupleField(
                    YRegisterTag,
                    1,
                    oldIndex,
                    0
                );
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(close, at);
                EmitSavedTupleField(
                    YRegisterTag,
                    4,
                    1,
                    4
                );
                int loop = Label();
                int skip = Label();
                int wait = Label();
                Mark(loop);
                owner.Op(LoopReceive, LabelTag, wait);
                owner.Operand(XRegisterTag, 0);
                owner.EmitRecordTest(
                    skip,
                    XRegisterTag,
                    0,
                    tag,
                    3
                );
                owner.EmitTuplePart(0, 1, 0);
                EmitReceiveCompare(
                    0,
                    0,
                    skip,
                    false
                );
                owner.instructions.WriteByte(RemoveMessage);
                accepted(at);
                Mark(skip);
                owner.Op(LoopReceiveEnd, LabelTag, loop);
                EmitLiteralWaitTimeout(loop, wait, delay);
                timeout(at);
            };

            Action<BeamSourceLocation>? Plan(Expr continuation)
            {
                if (continuation is not Expr.Sequence
                    {
                        Items: [
                            var operation,
                            Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: var message } send,
                            Expr.Call
                        {
                            Arguments: [
                                    Expr.Variable caller,
                                    Expr.RecordUpdate
                            {
                                Value: Expr.Variable target,
                                Fields: [{ Value: Expr.Variable replacement } field]
                            } update
                                ]
                        } tail
                        ]
                    } || UnwrapWildcardMatch(operation) is not Expr.Call
                    {
                        Arguments: [Expr.Variable handle, Expr.RecordAccess { Value: Expr.Variable source } read]
                    } invoke || !HasOrdinaryClosedTryTarget(invoke) || !HasOrdinaryClosedTryTarget(tail)
                    || handle.Name != payload.Name || replacement.Name != payload.Name
                    || caller.Name != parent.Name || to.Name != recipient.Name
                    || read.Name != record.Tag.Name || update.Name != record.Tag.Name
                    || read.Arity != record.Count || update.Arity != record.Count
                    || source.Name != record.Alias!.Name || target.Name != record.Alias.Name
                    || read.Index <= 0 || read.Index >= record.Count || field.Index <= 0 || field.Index >= record.Count
                    || !TryFoldSourceConstant(message, out var value))
                {
                    return null;
                }

                return at =>
                {
                    EmitSavedRecordField(1, read.Index, 1);
                    EmitRangeTrim(1, 4);
                    ReloadOutgoingY(3, 0);
                    at = EmitBranchCall(invoke, at);
                    owner.EmitConstant(value, 1);
                    ReloadOutgoingY(2, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        2
                    );
                    EmitRangeTrim(1, 3);
                    EmitMessageSource(send, at);
                    EmitOwnedRecordHeap(record.Count + 1, 0);
                    EmitStackRecordUpdateTo(
                        record.Count,
                        1,
                        1,
                        true,
                        (field.Index, YRegisterTag, 2, 0)
                    );
                    ReloadOutgoingY(0, 0);
                    EmitProtectedProjectionTail(tail, 3, at);
                };
            }
        }
    }
}
