using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReturnsAtomOrBooleanPair(Expr.Call call, Atom atom)
        {
            int arity = call.Arguments.Count;
            if (call.Module is not null || call.DynamicRemote || owner.IsDeclaredNative((call.Function, arity))
                || !localFunctions.TryGetValue((call.Function, arity), out var function))
            {
                return false;
            }

            return function.Clauses.All(row => Safe(row.Body));

            bool Safe(Expr value) => value switch
            {
                Expr.Literal literal => literal.Value.Equals(atom),
                Expr.Tuple { Items: [Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False or ErlangBooleanAtoms.True } }, _] } => true,
                Expr.Case choice => choice.Clauses.All(row => Safe(row.Body)),
                Expr.If branch => branch.Clauses.All(row => Safe(row.Body)),
                Expr.Sequence { Items: [.., var last] } => Safe(last),
                _ => false
            };
        }

        private sealed record EventReply(Expr.Binary Send, Term Key, Term Result);

        private static EventReply? ReadEventReply(Expr item, Erlang.Pattern.Variable from, Erlang.Pattern.Variable token) =>
            item is Expr.Binary
            {
                Operator: ErlangOperators.Send, Left: Expr.Variable origin,
                Right: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable reference, var body] }
            } send
                && origin.Name == from.Name && reference.Name == token.Name && TryFoldSourceConstant(body, out var result)
                ? new(send, tag.Value, result) : null;

        private sealed record EventCapture(
            Expr.Case Choice,
            EventRecord Record,
            int Field,
            Term Skip,
            Expr.Binary Send,
            Term Key
        );

        private static EventCapture? ReadEventCapture(
            Expr body,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable data,
            params Erlang.Pattern.Variable[] visible
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Variable source, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple first], Body: Expr.Literal },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple second], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Tuple
                                {
                                    Items: [Expr.Literal key, Expr.Variable value]
                                }
                            } send, Expr.Literal]
                        }
                    }]
                } choice
                || source.Name != state.Name || value.Name != data.Name || first.Items.Count != second.Items.Count
                || ReadSingleTupleField(first) is not { Field: Erlang.Pattern.Literal skip } a
                || ReadSingleTupleField(second) is not { Field: Erlang.Pattern.Variable pid } b
                || a.Index != b.Index || !a.Tag.Equals(b.Tag) || target.Name != pid.Name
                || !DistinctBindings([.. visible, state, data, pid]) || ReadEventRecord(second) is not { } record)
            {
                return null;
            }

            return new(
                choice,
                record,
                a.Index,
                skip.Value,
                send,
                key.Value
            );
        }

        private sealed record EventOutput(Expr.Call Call, Term Prefix, Expr.Call? Project);

        private EventOutput? ReadEventOutput(
            Expr body,
            Erlang.Pattern.Variable from,
            Erlang.Pattern.Variable data,
            Erlang.Pattern.Variable state
        )
        {
            if (body is not Expr.Call { Arguments: [Expr.Literal key, var subject, Expr.Variable a, Expr.Variable b, Expr.Variable c] } call
                || a.Name != from.Name || b.Name != from.Name || c.Name != state.Name || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            if (subject is Expr.Call projection && MatchesVariables(projection.Arguments, data) && TryResolveOrdinaryCallTarget(projection, out _))
            {
                return new(call, key.Value, projection);
            }

            return subject is Expr.Variable value && value.Name == data.Name ? new(call, key.Value, null) : null;
        }

        private sealed record EventAttempt(
            Expr.Call Read,
            Expr.Call Leader,
            Expr.Binary Forward,
            Expr.Case Permission,
            Expr.Call Check,
            EventCapture Capture,
            Expr.Case Choice,
            int Field,
            EventOutput Converted,
            EventOutput Plain,
            EventReply Success,
            EventReply Failure,
            Expr.Call After,
            Term Result
        );

        private EventAttempt? ReadEventAttempt(StateEvent row)
        {
            if (row is not
                {
                    Alias: { } message, Record: null, Row.Guard: null, Pattern.Items: [
                    _, Erlang.Pattern.Variable from, Erlang.Pattern.Variable token, Erlang.Pattern.Variable request],
                    Row.Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: var any, Value: Expr.Try
                            {
                                Body: Expr.Call read, After: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }], Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Call { Function: AutoImportNames.GroupLeader, Arguments: [] } leader,
                                        Right: Expr.Variable raw
                                    } forward
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, Erlang.Pattern.Variable data] }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Case
                                        {
                                            Value: Expr.Call check, Clauses: [
                                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Literal },
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                                Body: Expr.Sequence
                                                {
                                                    Items: [var capture, Expr.Case
                                                    {
                                                        Value: Expr.Binary
                                                        {
                                                            Operator: ErlangOperators.AndAlso, Left: Expr.Variable selector, Right: Expr.RecordAccess field
                                                        },
                                                        Clauses: [
                                                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var yes },
                                                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var no }]
                                                    } choice]
                                                }
                                            }]
                                        } permission,
                                    var success]
                                    }
                                }], Catches: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } fail], Body: var failed }]
                            }
                        },
                        Expr.Call { Arguments: [] } after, var result]
                    }
                }
                || !IsWildcard(any) || !fail.Items.All(IsWildcard) || !DistinctBindings(
                    row.State,
                    message,
                    from,
                    token,
                    request,
                    flag,
                    data
                )
                || !MatchesVariables(
                    read.Arguments,
                    request,
                    from,
                    row.State
                ) || !ReturnsAtomOrBooleanPair(read, other)
                || !owner.ResolvesErlangBif(leader) || raw.Name != message.Name
                || !MatchesVariables(check.Arguments, from, row.State) || !TryResolveOrdinaryCallTarget(check, out _)
                || ReadEventCapture(
                    capture,
                    row.State,
                    data,
                    message,
                    from,
                    token,
                    request,
                    flag
                ) is not { } copied
                || selector.Name != flag.Name || !ReadsEventField(field, copied.Record, row.State)
                || ReadEventOutput(
                    yes,
                    from,
                    data,
                    row.State
                ) is not { Project: not null } converted
                || ReadEventOutput(
                    no,
                    from,
                    data,
                    row.State
                ) is not { Project: null } plain
                || ReadEventReply(success, from, token) is not { } good || ReadEventReply(failed, from, token) is not { } bad
                || !TryResolveOrdinaryCallTarget(after, out _) || ReadStateEventResult(result, row.State) is not { } key)
            {
                return null;
            }

            return new(
                read,
                leader,
                forward,
                permission,
                check,
                copied,
                choice,
                field.Index,
                converted,
                plain,
                good,
                bad,
                after,
                key
            );
        }

        private void EmitEventReply(EventReply plan, bool failed)
        {
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(plan.Key);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(plan.Result);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills(failed ? [1, 2, 4] : [1, 2]);
            EmitMessageSource(plan.Send, location);
        }

        private void EmitEventOutput(EventOutput plan)
        {
            var at = location;
            if (plan.Project is { } call)
            {
                ReloadOutgoingY(4, 0);
                owner.EmitSlotKills([4, 5]);
                at = EmitBranchCall(call, at);
            }
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(1, 2);
            if (plan.Project is not null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(3, 4);
            }
            else
            {
                ReloadOutgoingY(3, 4);
                ReloadOutgoingY(4, 1);
                owner.EmitSlotKills([4, 5]);
            }
            owner.EmitConstant(plan.Prefix, 0);
            EmitBranchCall(plan.Call, at);
        }

        private bool PlanEventAttempt(CursorFlow flow, CursorBlock entry, StateEvent row)
        {
            if (ReadEventAttempt(row) is not { } plan)
            {
                return false;
            }
            var invalid = CursorCaseFailure(flow, plan.Choice, 0);
            invalid.Incoming = true;
            var badRecord = new CursorBlock(() =>
            {
                if (CaseSourceLocation(plan.Capture.Choice) is { } source)
                {
                    owner.EmitLine(source);
                }
                owner.Op(CaseEnd, YRegisterTag, 3);
            })
            { Incoming = true };
            flow.Fail(badRecord);
            var denied = CursorCaseFailure(flow, plan.Permission, 0);
            denied.Incoming = true;
            var done = new CursorBlock(() =>
            {
                EmitBranchCall(plan.After, location);
                EmitStateEventResult(plan.Result, 3, 6);
            })
            { Incoming = true };
            var caught = new CursorBlock(() =>
            {
                owner.Op(TryCase, YRegisterTag, 5);
                EmitEventReply(plan.Failure, true);
            })
            { Incoming = true };
            var forwarded = new CursorBlock(() =>
            {
                owner.EmitSlotKills([0, 1, 2]);
                Call(plan.Leader.Module, plan.Leader.Function, 0);
                ReloadOutgoingY(4, 1);
                owner.EmitSlotKills([4]);
                EmitMessageSource(plan.Forward, location);
                JumpTo(done.Label);
            })
            { Incoming = true };
            var send = new CursorBlock(() =>
            {
                EmitEventReply(plan.Success, false);
                JumpTo(done.Label);
            })
            { Incoming = true };
            var direct = new CursorBlock(() => EmitEventOutput(plan.Plain)) { Incoming = true };
            var converted = new CursorBlock(() =>
            {
                EmitEventOutput(plan.Converted);
                JumpTo(send.Label);
            })
            { Incoming = true };
            var selected = new CursorBlock(() =>
            {
                owner.Op(ExactEqualTest, LabelTag, direct.Label);
                owner.Operand(YRegisterTag, 5);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                owner.EmitTuplePart(
                    3,
                    plan.Field,
                    0,
                    YRegisterTag
                );
                owner.EmitMembershipSelect(0, invalid.Label, [(Term.A(ErlangBooleanAtoms.False), direct.Label),
                    (Term.A(ErlangBooleanAtoms.True), converted.Label)]);
            })
            { Incoming = true };
            var capture = new CursorBlock(() =>
            {
                var copy = plan.Capture;
                owner.EmitRecordTest(
                    badRecord.Label,
                    YRegisterTag,
                    3,
                    copy.Record.Tag,
                    copy.Record.Count
                );
                owner.EmitTuplePart(
                    3,
                    copy.Field,
                    0,
                    YRegisterTag
                );
                EmitSavedTupleField(
                    YRegisterTag,
                    0,
                    1,
                    4
                );
                owner.Op(ExactNotEqualTest, LabelTag, selected.Label);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(copy.Skip);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(copy.Key);
                owner.Operand(YRegisterTag, 4);
                owner.EmitSlotKills([0]);
                EmitMessageSource(copy.Send, location);
            })
            { Incoming = true };
            entry.Emit = () =>
            {
                EmitFrameAllocation(6, 6);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(3, 1);
                SaveOutgoingX(4, 2);
                SaveOutgoingX(1, 3);
                SaveOutgoingX(0, 4);
                owner.Op(TryEnter, YRegisterTag, 5);
                owner.Operand(LabelTag, caught.Label);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, 5);
                var at = EmitBranchCall(plan.Read, location);
                SaveOutgoingX(0, 0);
                owner.Op(TryEnd, YRegisterTag, 5);
                owner.Op(IsTuple, LabelTag, forwarded.Label);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    0,
                    5
                );
                ReloadOutgoingY(3, 1);
                owner.EmitSlotKills([4]);
                ReloadOutgoingY(1, 0);
                EmitBranchCall(plan.Check, at);
                owner.EmitMembershipSelect(0, denied.Label, [(Term.A(ErlangBooleanAtoms.False), send.Label),
                    (Term.A(ErlangBooleanAtoms.True), capture.Label)]);
            };
            foreach (var block in new[] { capture, selected, converted, direct, send, forwarded, caught, done })
            {
                flow.Place(block);
            }

            return true;
        }

        private bool TryEmitStateEvents(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 2
                || function.Clauses is not [_, .., var first, var last] || ReadEventRecord(last.Patterns[1]) is not { } common)
            {
                return false;
            }

            var flow = new CursorFlow();
            var fallback = new CursorBlock { Incoming = true };
            var groups = new SortedDictionary<int, SortedDictionary<Atom, List<StateEvent>>>();
            foreach (var row in function.Clauses.SkipLast(2))
            {
                Erlang.Pattern.Variable? alias = null;
                var source = row.Patterns[0];
                if (source is AliasPattern bound)
                {
                    if (!TryReadPatternAlias(bound, out var variable, out source) || IsWildcard(variable))
                    {
                        return false;
                    }
                    alias = variable;
                }
                if (source is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, ..] } tuple
                    || tuple.Items.Count is < 2 or > 5)
                {
                    return false;
                }

                var record = ReadEventRecord(row.Patterns[1]);
                var state = record?.Alias ?? row.Patterns[1] as Erlang.Pattern.Variable;
                if (state is null || IsWildcard(state) || alias?.Name == state.Name
                    || record is not null && (!record.Tag.Equals(common.Tag) || record.Count != common.Count))
                {
                    return false;
                }
                if (!groups.TryGetValue(tuple.Items.Count, out var indexed))
                {
                    indexed = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(tuple.Items.Count, indexed);
                }
                if (!indexed.TryGetValue(key, out var rows))
                {
                    rows = [];
                    indexed.Add(key, rows);
                }
                rows.Add(new(
                    row,
                    tuple,
                    alias,
                    state,
                    record
                ));
            }

            if (groups.Count < 2)
            {
                return false;
            }
            var widths = groups.Keys.ToDictionary(width => width, _ => new CursorBlock { Incoming = true });
            flow.Place(new(() => owner.EmitTupleArityDispatch(fallback.Label,
                groups.Keys.Select(width => (width, widths[width].Label)).ToArray())));
            foreach (var (width, tags) in groups.Reverse())
            {
                bool expanded = width is 3 or 4;
                var destinations = tags.Keys.ToDictionary(key => key, _ => new CursorBlock { Incoming = tags.Count > 1 });
                var group = widths[width];
                group.Emit = () =>
                {
                    for (int i = 0; i < (expanded ? width : 1); ++i)
                    {
                        owner.EmitTuplePart(0, i, i + 2);
                    }
                    if (tags.Count == 1)
                    {
                        owner.EmitAtomTest(2, tags.Keys.First().Name, fallback.Label);
                    }
                    else
                    {
                        owner.EmitMembershipSelect(2, fallback.Label, tags.Keys.Select(key => ((Term)key, destinations[key].Label)));
                    }
                };
                flow.Place(group);
                foreach (var (key, rows) in tags.Reverse())
                {
                    var block = destinations[key];
                    flow.Place(block);
                    bool accepted = width switch
                    {
                        2 => PlanFieldEvent(block, rows, failure),
                        3 => PlanPayloadEvent(block, rows, fallback),
                        4 when rows.Count == 1 => PlanEventAttempt(flow, block, rows[0]),
                        4 => PlanProjectedEvents(flow, block, rows),
                        5 => PlanMatchedEvents(
                            flow,
                            block,
                            rows,
                            fallback,
                            failure
                        ),
                        _ => false
                    };
                    if (!accepted)
                    {
                        return false;
                    }
                }
            }

            return PlanEventFallback(
                flow,
                fallback,
                first,
                last,
                failure
            ) && flow.Write(this);
        }
    }
}
