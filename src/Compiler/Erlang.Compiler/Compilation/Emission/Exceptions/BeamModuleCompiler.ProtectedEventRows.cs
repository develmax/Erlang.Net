using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool MatchesEventWrite(Expr.RecordUpdate update, EventRecord record, string binding)
        {
            return update is { Value: Expr.Variable ownerName, Fields: [var change] }
                && ownerName.Name == binding && update.Name == record.Tag.Name && update.Arity == record.Count
                && update.Arity < RecordUpdateArityLimit && change.Index > 0 && change.Index < update.Arity;
        }

        private sealed record EventRecovery(
            Atom Class,
            Atom Reason,
            Expr.Call Call,
            int Field
        );

        private EventRecovery? ReadEventRecovery(
            Expr.Try attempt,
            Expr.Call handler,
            EventRecord state,
            out string? second
        )
        {
            second = null;
            if (attempt is not
                {
                    After: null, Clauses.Count: 0, Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom kind },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom reason }, var detail] },
                                    var stack
                                ]
                            }]
                        }
                    ]
                } || !IsEffectWildcard(detail) || !IsEffectWildcard(stack)
                || handler.Arguments is not [Expr.Variable context, Expr.Variable payload]
                || !state.Fields.TryGetValue(context.Name, out int field)
                || !TryResolveOrdinaryCallTarget(handler, out var module))
            {
                return null;
            }

            second = payload.Name;

            return new(
                kind,
                reason,
                handler with { Module = module },
                field
            );
        }

        private void EmitRecoveredStateEvent(
            EventRecord state,
            Atom reply,
            int slot,
            int frame
        )
        {
            EmitOwnedRecordHeap(state.Count + 1 + 3, 1);
            EmitOwnedRecordUpdate(
                state.Count,
                YRegisterTag,
                0,
                0,
                [(slot, XRegisterTag, 0, null)]
            );
            EmitWrappingPair(reply, 0);
            owner.EmitFrameReturn(frame);
        }

        private Action? ReadStateEventBody(Clause row)
        {
            if (row is not { Guard: null, Patterns: [_, var pattern] }
                || ReadEventRecord(pattern) is not { Alias: { } alias } state)
            {
                return null;
            }

            if (row.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Try
                    {
                        Body: Expr.Call { Arguments: [Expr.Variable arg] } protectedCall,
                        Catches: [{ Body: Expr.Call handler }]
                    } attempt,
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom direct }, Expr.Variable final] }
                    ]
                } && final.Name == alias.Name && arg.Name == alias.Name
                && TryResolveOrdinaryCallTarget(protectedCall, out var target)
                && ReadEventRecovery(
                    attempt,
                    handler,
                    state,
                    out var extra
                ) is { } recovery
                && state.Fields.TryGetValue(extra!, out int context))
            {
                return () =>
                {
                    int failed = Label();
                    int join = Label();
                    int propagate = Label();
                    EmitFrameAllocation(2, 2);
                    SaveOutgoingX(1, 0);
                    owner.Op(TryEnter, YRegisterTag, 1);
                    owner.Operand(LabelTag, failed);
                    owner.MoveToX0(XRegisterTag, 1);
                    EmitBranchCall(protectedCall with { Module = target }, location);
                    owner.Op(TryEnd, YRegisterTag, 1);
                    owner.Op(Jump, LabelTag, join);
                    EmitMatchedExceptionClass(
                        failed,
                        1,
                        recovery.Class,
                        propagate
                    );
                    owner.EmitRecordTest(
                        propagate,
                        XRegisterTag,
                        1,
                        recovery.Reason,
                        2
                    );
                    EmitSavedRecordField(0, context, 1);
                    EmitSavedRecordField(0, recovery.Field, 0);
                    EmitBranchCall(recovery.Call, location);
                    Mark(join);
                    EmitStackPair(direct, 0, 2);
                    EmitUncaughtException(propagate);
                };
            }

            Expr.Call action;
            Atom tag;
            Expr.RecordUpdate update;
            if (row.Body is Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom unbound }, Expr.RecordUpdate { Fields: [{ Value: Expr.Call call }] } inline]
                })
            {
                action = call;
                tag = unbound;
                update = inline;
            }
            else if (row.Body is Expr.Sequence
            {
                Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call assigned },
                        Expr.Tuple
                {
                    Items: [
                                Expr.Literal { Value: Atom bound },
                                Expr.RecordUpdate { Fields: [{ Value: Expr.Variable reference }] } output
                            ]
                }
                    ]
            } && !IsWildcard(result) && result.Name != alias.Name && !state.Fields.ContainsKey(result.Name)
                && reference.Name == result.Name)
            {
                action = assigned;
                tag = bound;
                update = output;
            }
            else
            {
                return null;
            }
            if (!MatchesEventWrite(update, state, alias.Name) || !TryResolveOrdinaryCallTarget(action, out var module))
            {
                return null;
            }

            var positions = new List<int>();
            var constants = new List<(int, Term)>();
            foreach (var argument in action.Arguments)
            {
                if (argument is Expr.Variable input && constants.Count == 0 && positions.Count < 2
                    && state.Fields.TryGetValue(input.Name, out int index))
                {
                    positions.Add(index);
                }
                else if (TryFoldSourceConstant(argument, out var value))
                {
                    constants.Add((positions.Count + constants.Count, value));
                }
                else
                {
                    return null;
                }
            }

            return () =>
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                for (int j = 0; j < positions.Count; j++)
                {
                    owner.EmitTuplePart(1, positions[j], j);
                }
                owner.EmitOrderedTailMoves([], constants);
                EmitBranchCall(action with { Module = module }, location);
                EmitRecoveredStateEvent(
                    state,
                    tag,
                    update.Fields[0].Index,
                    1
                );
            };
        }

        private Action<int>? ReadProtectedStateChange(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload] }, var pattern
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated,
                            Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable supplied }] } prepare
                        },
                            Expr.Call { Arguments: [Expr.Variable parent] } setup,
                            Expr.Try
                        {
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Call { Arguments: [Expr.Variable source] } action,
                                        Expr.Tuple
                                {
                                    Items: [
                                                Expr.Literal { Value: Atom tag },
                                                Expr.RecordUpdate
                                    {
                                        Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable field] } finish }]
                                    } result
                                            ]
                                }
                                    ]
                            },
                            Catches: [
                                {
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                                Expr.Call handler,
                                                Expr.Tuple { Items: [Expr.Literal { Value: Atom fallback }, Expr.Variable saved] }
                                            ]
                                    }
                                }
                                ]
                        } attempt
                        ]
                    }
                } || ReadEventRecord(pattern) is not { Alias: { } state } record
                || !DistinctBindings(payload, updated, state) || record.Fields.ContainsKey(payload.Name)
                || record.Fields.ContainsKey(updated.Name) || supplied.Name != payload.Name || saved.Name != state.Name
                || source.Name != updated.Name || !MatchesEventWrite(prepare, record, state.Name)
                || !MatchesEventWrite(result, record, updated.Name)
                || !record.Fields.TryGetValue(parent.Name, out int ownerField)
                || !record.Fields.TryGetValue(field.Name, out int sourceField)
                || !TryResolveOrdinaryCallTarget(setup, out var initial)
                || !TryResolveOrdinaryCallTarget(action, out var target)
                || !TryResolveOrdinaryCallTarget(finish, out var ending)
                || ReadEventRecovery(
                    attempt,
                    handler,
                    record,
                    out var argument
                ) is not { } recovery
                || argument != payload.Name)
            {
                return null;
            }

            return miss =>
            {
                int failed = Label();
                int propagate = Label();
                EmitProvenTupleTag(
                    0,
                    key,
                    2,
                    miss
                );
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    1,
                    record.Tag,
                    record.Count
                );
                EmitFrameAllocation(2, 4, record.Count + 1);
                owner.EmitSlotKills([0, 3]);
                SaveOutgoingX(1, 2);
                EmitRangeProjection(0, 1, 1);
                EmitOwnedRecordUpdate(
                    record.Count,
                    XRegisterTag,
                    1,
                    0,
                    [(prepare.Fields[0].Index, YRegisterTag, 1, null)],
                    YRegisterTag
                );
                owner.EmitTuplePart(1, ownerField, 0);
                var at = EmitBranchCall(setup with { Module = initial }, location);
                owner.Op(TryEnter, YRegisterTag, 3);
                owner.Operand(LabelTag, failed);
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(action with { Module = target }, at);
                EmitSavedRecordField(2, sourceField, 0);
                EmitBranchCall(finish with { Module = ending }, at);
                owner.Op(TryEnd, YRegisterTag, 3);
                EmitRecoveredStateEvent(
                    record,
                    tag,
                    result.Fields[0].Index,
                    4
                );
                EmitMatchedExceptionClass(
                    failed,
                    3,
                    recovery.Class,
                    propagate
                );
                owner.EmitRecordTest(
                    propagate,
                    XRegisterTag,
                    1,
                    recovery.Reason,
                    2
                );
                EmitSavedRecordField(2, recovery.Field, 0);
                ReloadOutgoingY(1, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(3, 1);
                EmitBranchCall(recovery.Call, location);
                EmitStackPair(fallback, 0, 1);
                EmitUncaughtException(propagate);
            };
        }

        private bool TryEmitProtectedStateRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 3
                || ReadLoggedStateFallback(function.Clauses[^1]) is not { Detail: null } fallback)
            {
                return false;
            }

            Action<int>? change = null;
            StateEnvelope? envelope = null;
            var choices = new Dictionary<Term, (EventRecord State, StateEnvelope? Head, Action Body)>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns[0] is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom }, Erlang.Pattern.Variable] }
                    && ReadProtectedStateChange(row) is { } transition && change is null && envelope is null)
                {
                    change = transition;
                    continue;
                }

                if (ReadEventRecord(row.Patterns[1]) is not { } state || ReadStateEventBody(row) is not { } action)
                {
                    return false;
                }
                if (row.Patterns[0] is Erlang.Pattern.Literal { Value: Atom atom } && envelope is null
                    && choices.TryAdd(atom, (state, null, action)))
                {
                    continue;
                }
                if (change is null && ReadStateEnvelope(row.Patterns[0]) is { Key: { } key, Condition: null } selected
                    && (envelope is null ? choices.Count == 0 : selected.Name.Equals(envelope.Name)
                        && selected.Width == envelope.Width && selected.Selector == envelope.Selector
                        && selected.Payload == envelope.Payload)
                    && choices.TryAdd(key, (state, selected, action)))
                {
                    envelope ??= selected;
                    continue;
                }

                return false;
            }
            if (choices.Count < 2 || change is null && envelope is null)
            {
                return false;
            }

            // Labels for the secondary tests and shared fallback are assigned
            // before the bodies, which may themselves contain protected code.
            int miss = Label();
            if (change is not null)
            {
                int scalar = Label();
                owner.Op(IsTuple, LabelTag, scalar);
                owner.Operand(XRegisterTag, 0);
                change(miss);
                Mark(scalar);
            }
            if (envelope is not null)
            {
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    0,
                    envelope.Name,
                    envelope.Width
                );
                owner.EmitTuplePart(0, envelope.Selector, 2);
                owner.EmitTuplePart(0, envelope.Payload, 3);
            }
            var arms = choices.OrderByDescending(pair => pair.Key, Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true)))
                .Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            EmitLiteralBranches(envelope is null ? 0 : 2, miss, arms.Select(a => (a.Key, a.Entry)).ToArray());
            foreach (var (_, branch, entry) in arms)
            {
                Mark(entry);
                if (branch.Head is not null)
                {
                    EmitStateEnvelope(
                        branch.Head,
                        3,
                        2,
                        miss
                    );
                }
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    1,
                    branch.State.Tag,
                    branch.State.Count
                );
                branch.Body();
            }
            Mark(miss);
            EmitLoggedStateFallback(fallback);

            return true;
        }
    }
}
