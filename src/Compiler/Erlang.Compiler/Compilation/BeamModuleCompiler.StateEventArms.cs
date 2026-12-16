using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StateEvent(
            Clause Row,
            Erlang.Pattern.Tuple Pattern,
            Erlang.Pattern.Variable? Alias,
            Erlang.Pattern.Variable State,
            EventRecord? Record
        );

        private static Term? ReadStateEventResult(Expr body, Erlang.Pattern.Variable state) =>
            body is Expr.Tuple { Items: [Expr.Literal key, Expr.Variable same] } && state.Name == same.Name ? key.Value : null;

        private void EmitStateEventResult(Term key, int slot, int frame)
        {
            EmitOwnedRecordHeap(3, frame == 0 ? 2 : 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(frame == 0 ? XRegisterTag : YRegisterTag, slot);
            if (frame == 0)
            {
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitFrameReturn(frame);
            }
        }

        private static bool ReadsEventField(Expr.RecordAccess field, EventRecord record, Erlang.Pattern.Variable state) =>
            field.Value is Expr.Variable input && input.Name == state.Name && field.Name == record.Tag.Name
                && field.Arity == record.Count && field.Index > 0 && field.Index < record.Count;

        private Action? PlanEventUpdate(StateEvent row, Expr body, RecordUpdateField? computed = null)
        {
            if (row.Record is not { } record || body is not Expr.Tuple
                {
                    Items: [
                    Expr.Literal prefix, Expr.RecordUpdate { Value: Expr.Variable old } update]
                }
                || old.Name != row.State.Name || update.Name != record.Tag.Name || update.Arity != record.Count
                || update.Arity >= RecordUpdateArityLimit || update.Fields.Count == 0)
            {
                return null;
            }

            var fields = new SortedDictionary<int, Action>();
            foreach (var item in update.Fields)
            {
                if (item.Index <= 0 || item.Index >= update.Arity || fields.ContainsKey(item.Index))
                {
                    return null;
                }
                if (ReferenceEquals(item, computed))
                {
                    fields.Add(item.Index, () => owner.Operand(XRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(item.Value, out var value))
                {
                    fields.Add(item.Index, () => owner.LiteralOperand(value));
                }
                else
                {
                    return null;
                }
            }

            return () =>
            {
                EmitOwnedRecordHeap(update.Arity + 4, computed is null ? 0 : 1);
                owner.Op(UpdateRecord, AtomTag, owner.Intern(fields.Count == 1 ? ReuseRecordUpdateHint : CopyFreshRecordUpdateHint));
                owner.Operand(BeamWire.UnsignedTag, update.Arity);
                owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2 * fields.Count);
                foreach (var (index, field) in fields)
                {
                    owner.Operand(BeamWire.UnsignedTag, index + 1);
                    field();
                }
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(prefix.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            };
        }

        private bool PlanEventFallback(
            CursorFlow flow,
            CursorBlock entry,
            Clause first,
            Clause last,
            int failure
        )
        {
            if (first is not
                {
                    Guard: Expr.Call { Function: AutoImportNames.IsPid } test, Patterns: [
                    Erlang.Pattern.Variable message, var guarded], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: Expr.Variable sent } send, var body]
                    }
                }
                || last is not { Guard: null, Patterns: [Erlang.Pattern.Variable ignored, var otherwise] }
                || ReadEventRecord(guarded) is not { Alias: { } state, Fields.Count: 1 } record
                || ReadEventRecord(otherwise) is not { Alias: { } other, Fields.Count: 0 } backup
                || !record.Tag.Equals(backup.Tag) || record.Count != backup.Count || !record.Fields.TryGetValue(to.Name, out int index)
                || !DistinctBindings(message, state) || message.Name == to.Name || sent.Name != message.Name
                || !IndependentVariables([ignored], other) || !MatchesVariables(test.Arguments, new Erlang.Pattern.Variable(to.Name))
                || !owner.ResolvesErlangBif(test) || ReadStateEventResult(body, state) is not { } yes
                || ReadStateEventResult(last.Body, other) is not { } no)
            {
                return false;
            }

            var end = new CursorBlock(() => EmitStateEventResult(no, 1, 0)) { Incoming = true };
            entry.Emit = () =>
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    record.Tag,
                    record.Count
                );
                owner.EmitTuplePart(1, index, 2);
                owner.Op(IsPid, LabelTag, end.Label);
                owner.Operand(XRegisterTag, 2);
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, 2);
                EmitMessageSource(send, location);
                EmitStateEventResult(yes, 0, 1);
            };
            flow.Place(entry);
            flow.Place(end);

            return true;
        }

        private bool PlanFieldEvent(CursorBlock entry, List<StateEvent> rows, int failure)
        {
            if (rows is not [
                {
                    Row.Guard: null, Record: { Fields.Count: 1 } record, Alias: null,
                    Pattern.Items: [_, Erlang.Pattern.Variable input], Row.Body: Expr.Tuple
                    {
                        Items: [_, Expr.RecordUpdate
                        {
                            Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable item, Expr.Variable previous] } call } computed]
                        }]
                    } body
                } row]
                || !DistinctBindings(input, row.State) || !record.Fields.TryGetValue(previous.Name, out int index)
                || input.Name == previous.Name || item.Name != input.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || PlanEventUpdate(row, body, computed) is not { } reply)
            {
                return false;
            }
            entry.Emit = () =>
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    record.Tag,
                    record.Count
                );
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(1, index, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitBranchCall(call, location);
                reply();
            };

            return true;
        }

        private bool PlanMatchedEvents(
            CursorFlow flow,
            CursorBlock entry,
            List<StateEvent> rows,
            CursorBlock miss,
            int failure
        )
        {
            if (rows is not [
                {
                    Alias: { } message, Record: { Fields.Count: 1 } record,
                    Pattern.Items: [_, Erlang.Pattern.Variable reference, Erlang.Pattern.Literal marker, var one, Erlang.Pattern.Variable reason],
                    Row.Guard: null, Row.Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal skip], Body: Expr.Literal },
                            {
                                Guard: null, Patterns: [var any], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: var format }, Expr.Call write]
                                }
                            }]
                        },
                            var result]
                    }
                } first,
                {
                    Alias: null, Record: { Fields.Count: 1 } alternate,
                    Pattern.Items: [_, Erlang.Pattern.Variable other, Erlang.Pattern.Literal same, var two, var three],
                    Row.Guard: null, Row.Body: Expr.Tuple { Items: [Expr.Literal left, Expr.Literal right, Expr.Variable state] }
                } second]
                || !DistinctBindings(
                    first.State,
                    message,
                    reference,
                    reason,
                    data
                ) || !DistinctBindings(second.State, other)
                || !IsWildcard(one) || !IsWildcard(two) || !IsWildcard(three) || !IsWildcard(any) || !same.Value.Equals(marker.Value)
                || !record.Fields.TryGetValue(reference.Name, out int a) || !alternate.Fields.TryGetValue(other.Name, out int b)
                || !record.Tag.Equals(alternate.Tag) || record.Count != alternate.Count || second.State.Name != state.Name
                || selector.Name != reason.Name || !MatchesVariables(write.Arguments, data) || !TryResolveOrdinaryCallTarget(write, out _)
                || ReadColumnList(format, 1, 3) is not { Values: [Expr.RecordAccess x, Expr.RecordAccess y, Expr.Variable copied] } call
                || copied.Name != message.Name || !ReadsEventField(x, record, first.State) || !ReadsEventField(y, record, first.State)
                || PlanEventUpdate(first, result) is not { } reply)
            {
                return false;
            }

            var complete = new CursorBlock(reply) { Incoming = true };
            var next = new CursorBlock(() =>
            {
                owner.EmitTuplePart(1, b, 2);
                owner.Op(ExactEqualTest, LabelTag, miss.Label);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 3);
                EmitOwnedRecordHeap(4, 2);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(left.Value);
                owner.LiteralOperand(right.Value);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            })
            { Incoming = true };
            entry.Emit = () =>
            {
                owner.EmitTuplePart(0, 2, 2);
                owner.Op(ExactEqualTest, LabelTag, miss.Label);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(marker.Value);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    record.Tag,
                    record.Count
                );
                owner.EmitTuplePart(1, a, 2);
                owner.EmitTuplePart(0, 1, 3);
                owner.Op(ExactEqualTest, LabelTag, next.Label);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 3);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(0, 4, 1);
                owner.Op(ExactNotEqualTest, LabelTag, complete.Label);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(skip.Value);
                EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
                owner.EmitTuplePart(
                    0,
                    x.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    0,
                    y.Index,
                    2,
                    YRegisterTag
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
                owner.EmitConstant(call.Prefix[0], 0);
                var at = EmitBranchCall(call.Call, location);
                EmitBranchCall(write, at);
            };
            flow.Place(complete);
            flow.Place(next);

            return true;
        }

        private sealed record EventAction(
            Expr.Call Call,
            Term Left,
            Term Right,
            Term? Prefix
        );

        private EventAction? ReadEventAction(
            Expr body,
            StateEvent row,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable value
        )
        {
            if (body is not Expr.Call { Arguments: [Expr.Variable first, var data, Expr.Literal a, Expr.Literal b, Expr.Variable last] } call
                || first.Name != input.Name || last.Name != row.State.Name || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }
            Term? prefix = null;
            if (data is Expr.List { Items: [Expr.Literal marker, var inner], Tail: null })
            {
                prefix = marker.Value;
                data = inner;
            }

            return data is Expr.Variable variable && variable.Name == value.Name ? new(
                call,
                a.Value,
                b.Value,
                prefix
            ) : null;
        }

        private bool PlanPayloadEvent(CursorBlock block, List<StateEvent> rows, CursorBlock miss)
        {
            if (rows is not [
                {
                    Record: null, Alias: null, Pattern.Items: [_, Erlang.Pattern.Variable source, var field],
                    Row.Body: Expr.Sequence { Items: [Expr.Call call, Expr.Call { Arguments: [] } after, var result] }
                } row]
                || !DistinctBindings(source, row.State) || !TryResolveOrdinaryCallTarget(after, out _)
                || ReadStateEventResult(result, row.State) is not { } key || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            Action project;
            if (field is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }
                && row.Row.Guard is null && DistinctBindings(
                    source,
                    row.State,
                    a,
                    b
                )
                && MatchesVariables(
                    call.Arguments,
                    a,
                    b,
                    source,
                    source,
                    row.State
                ))
            {
                project = () =>
                {
                    owner.EmitTupleCheck(4, 2, miss.Label);
                    EmitFrameAllocation(5, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitTuplePart(4, 0, 0);
                    owner.EmitTuplePart(4, 1, 1);
                    ReloadOutgoingY(0, 4);
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        2
                    );
                };
            }
            else if (field is Erlang.Pattern.Variable input && DistinctBindings(input, source, row.State)
                && row.Row.Guard is Expr.Call { Function: AutoImportNames.IsFunction } test
                && MatchesVariables(test.Arguments, input) && owner.ResolvesErlangBif(test)
                && ReadEventAction(
                    call,
                    row,
                    source,
                    input
                ) is { Prefix: null } action)
            {
                project = () =>
                {
                    owner.Op(IsFunction, LabelTag, miss.Label);
                    owner.Operand(XRegisterTag, 4);
                    EmitFrameAllocation(5, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitConstant(action.Left, 2);
                    owner.Op(Swap, XRegisterTag, 4);
                    owner.Operand(XRegisterTag, 1);
                    owner.MoveToX0(XRegisterTag, 3);
                    owner.EmitConstant(action.Right, 3);
                };
            }
            else
            {
                return false;
            }
            block.Emit = () =>
            {
                project();
                var at = EmitBranchCall(call, location);
                EmitBranchCall(after, at);
                EmitStateEventResult(key, 0, 1);
            };

            return true;
        }

        private sealed record ProjectedEvent(
            Expr.Call Format,
            EventAction Wrapped,
            Expr.RecordAccess? Access,
            EventAction? Plain,
            Expr.Call After,
            Term Result
        );

        private ProjectedEvent? ReadProjectedEvent(StateEvent row, Erlang.Pattern.Variable format)
        {
            if (row is not
                {
                    Record: null, Alias: null, Row.Guard: null, Pattern.Items: [
                    _, Erlang.Pattern.Variable input, _, Erlang.Pattern.Variable extra],
                    Row.Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call call },
                        var action, Expr.Call { Arguments: [] } after, var result]
                    }
                }
                || !DistinctBindings(
                    input,
                    format,
                    extra,
                    row.State,
                    value
                ) || !MatchesVariables(call.Arguments, format, extra)
                || !TryResolveOrdinaryCallTarget(call, out _) || !TryResolveOrdinaryCallTarget(after, out _)
                || ReadStateEventResult(result, row.State) is not { } key)
            {
                return null;
            }

            if (action is Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.RecordAccess { Value: Expr.Variable variable } access },
                        Body: var selected
                    },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var otherwise }]
                }
                && variable.Name == row.State.Name && ReadEventAction(
                    selected,
                    row,
                    input,
                    value
                ) is { Prefix: not null } yes
                && ReadEventAction(
                    otherwise,
                    row,
                    input,
                    value
                ) is { Prefix: null } no)
            {
                return new(
                    call,
                    yes,
                    access,
                    no,
                    after,
                    key
                );
            }

            return ReadEventAction(
                action,
                row,
                input,
                value
            ) is { Prefix: not null } single
                ? new(
                    call,
                    single,
                    null,
                    null,
                    after,
                    key
                ) : null;
        }

        private BeamSourceLocation EmitProjectedAction(EventAction action, bool trim, BeamSourceLocation previous)
        {
            if (action.Prefix is { } prefix)
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.LiteralOperand(prefix), 0, 1);
                owner.EmitConstant(action.Right, 3);
                owner.EmitConstant(action.Left, 2);
            }
            else
            {
                owner.EmitConstant(action.Left, 2);
                owner.EmitConstant(action.Right, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            ReloadOutgoingY(1, 4);
            ReloadOutgoingY(0, 0);
            if (trim)
            {
                EmitRangeTrim(1, 1);
            }
            else
            {
                owner.EmitSlotKills([0]);
            }

            return EmitBranchCall(action.Call, previous);
        }

        private BeamSourceLocation EmitEventFormat(Expr.Call format, bool projected)
        {
            EmitFrameAllocation(6, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            if (!projected)
            {
                owner.MoveToX0(XRegisterTag, 4);
            }

            return EmitBranchCall(format, location);
        }

        private bool PlanProjectedEvents(CursorFlow flow, CursorBlock entry, List<StateEvent> rows)
        {
            if (rows is not [
                { Pattern.Items: [_, _, Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Literal test, Erlang.Pattern.Variable item] }, _] } first,
                { Pattern.Items: [_, _, Erlang.Pattern.Variable field, _] } next]
                || ReadProjectedEvent(first, item) is not { Access: null } special
                || ReadProjectedEvent(next, field) is not { Access: { } access, Plain: { } simple } ordinary)
            {
                return false;
            }

            var done = new CursorBlock(() =>
            {
                EmitBranchCall(ordinary.After, location);
                EmitStateEventResult(ordinary.Result, 1, 2);
            })
            { Incoming = true };
            var plain = new CursorBlock(() => EmitProjectedAction(simple, false, CallLocation(ordinary.Format, location))) { Incoming = true };
            var fallback = new CursorBlock(() =>
            {
                var at = EmitEventFormat(ordinary.Format, false);
                owner.EmitRecordTest(
                    plain.Label,
                    YRegisterTag,
                    1,
                    Term.A(access.Name),
                    access.Arity
                );
                owner.EmitTuplePart(
                    1,
                    access.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitAtomTest(1, ErlangBooleanAtoms.False, plain.Label);
                EmitProjectedAction(ordinary.Wrapped, false, at);
                JumpTo(done.Label);
            })
            { Incoming = true };
            entry.Emit = () =>
            {
                owner.EmitNonemptyList(4, fallback.Label);
                owner.EmitListParts(
                    4,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.Op(ExactEqualTest, LabelTag, fallback.Label);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(test.Value);
                owner.EmitNonemptyList(2, fallback.Label);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitNilTest(XRegisterTag, 2, fallback.Label);
                var at = EmitEventFormat(special.Format, true);
                at = EmitProjectedAction(special.Wrapped, true, at);
                EmitBranchCall(special.After, at);
                EmitStateEventResult(special.Result, 0, 1);
            };
            flow.Place(fallback);
            flow.Place(plain);
            flow.Place(done);

            return true;
        }
    }
}
