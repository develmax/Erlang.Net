using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadIndexedEventGroup(List<Clause> rows, MemberDispatch flow)
        {
            if (ReadTaggedMemberRows(rows) is not { Count: > 1 } groups)
                return null;

            var choices = new SortedDictionary<Atom, Action>(MapKeyOrder);
            foreach (var (tag, branches) in groups)
            {
                if (branches[^1] is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        _, Erlang.Pattern.Variable key, Erlang.Pattern.Variable argument]
                        }, var head]
                    } apply
                    || ReadEventRecord(head) is not { Alias: not null } record || !flow.Matches(record)
                    || !IndependentMembers(record, key, argument))
                    return null;

                var plan = branches.Count switch
                {
                    1 => ReadMemberMapChange(
                        flow,
                        record,
                        key,
                        argument,
                        apply.Body
                    ),
                    2 => ReadGuardedMemberInsert(
                        flow,
                        record,
                        key,
                        argument,
                        branches[0],
                        apply.Body
                    ),
                    _ => null
                };
                if (plan is null)
                    return null;

                choices.Add(tag, plan);
            }

            return () =>
            {
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitTuplePart(0, 1, 3);
                owner.EmitTuplePart(0, 2, 4);
                EmitMemberTags(choices, flow);
            };
        }

        private Action? ReadMemberMapChange(
            MemberDispatch flow,
            EventRecord record,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable argument,
            Expr body
        )
        {
            if (record.Alias is not { } state || body is not Expr.Case
                {
                    Value: Expr.RecordAccess field, Clauses: [
                    {
                        Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable view, Value: Expr.Call notify },
                        Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call update },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable changed, Value: Expr.Map
                                {
                                    Base: Expr.Variable original,
                                    Fields: [{ Exact: false, Key: Expr.Variable updated, Value: Expr.Tuple triple }]
                                }
                            },
                        var response]
                        }
                    },
                    { Guard: null, Patterns: [var skip], Body: var same }]
                }
                || !TryReadPatternAlias(alias, out var table, out var pattern)
                || pattern is not MapPattern
                {
                    Fields: [
                        {
                            Key: Expr.Variable index, Value: Erlang.Pattern.Tuple
                            {
                                Items: [
                    Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable prior]
                            }
                        }]
                }
                || !IndependentMembers(
                    record,
                    key,
                    argument,
                    table,
                    first,
                    second,
                    prior,
                    view,
                    next,
                    changed
                )
                || !IsEffectWildcard(skip) || !flow.Unchanged(same, state) || !ReadsCheckedMember(field, record)
                || index.Name != key.Name || updated.Name != key.Name || original.Name != table.Name
                || !MatchesVariables(
                    triple.Items,
                    first,
                    second,
                    next
                )
                || ReadProjectedNotification(
                    notify,
                    record,
                    key,
                    argument
                ) is not { } report
                || ReadCheckedMember(update, record) is not { } method || !MatchesVariables(method.Arguments, argument, prior)
                || method.Index != report.Method.Index || ReadMemberPairWrite(
                    response,
                    record,
                    view,
                    changed
                ) is not { } write)
                return null;

            return () =>
            {
                EmitMemberRecordTest(flow);
                owner.EmitTuplePart(1, field.Index, 0);
                EmitMapTypeTest(0, flow.ReturnState);
                EmitVariableMapProjection(
                    flow.ReturnState,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    2
                );
                EmitTupleArityGuard(2, 3, flow.ReturnState);
                owner.EmitCallLine(report.Node, location);
                EmitUnaryGuardInstruction(AutoImportNames.Node, 0);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 5);
                EmitFrameAllocation(6, 6);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(0, 2);
                SaveOutgoingX(3, 3);
                SaveOutgoingX(4, 4);
                SaveOutgoingX(1, 5);
                SaveRequestField(1, method.Index, 0);
                owner.EmitTuplePart(1, report.Low, 3);
                owner.EmitTuplePart(1, report.High, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 4);
                owner.MoveToX0(XRegisterTag, 5);
                owner.EmitConstant(report.Method.Method, 5);
                var at = EmitPreparedApply(
                    notify,
                    4,
                    null,
                    CallLocation(report.Node, location)
                );
                EmitSavedRecordField(1, 2, 1);
                owner.Op(Swap, YRegisterTag, 4);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(method.Method, 3);
                ReloadOutgoingY(0, 2);
                EmitRangeTrim(1, 5);
                EmitPreparedApply(
                    update,
                    2,
                    null,
                    at
                );
                EmitOwnedRecordHeap(4, 1);
                EmitSavedRecordField(0, 0, 1);
                EmitSavedRecordField(0, 1, 2);
                owner.EmitTagMatchTuple(
                    0,
                    (XRegisterTag, 1),
                    (XRegisterTag, 2),
                    (XRegisterTag, 0)
                );
                EmitSavedMapPut(1, 2);
                EmitMemberPairWrite(
                    record,
                    write,
                    5,
                    1,
                    (YRegisterTag, 3),
                    (XRegisterTag, 0)
                );
            };
        }

        private Action? ReadGuardedMemberInsert(
            MemberDispatch flow,
            EventRecord record,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable argument,
            Clause before,
            Expr body
        )
        {
            if (record.Alias is not { } state || before.Patterns is not [
                    Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable target, var ignored] }, AliasPattern alias]
                || !TryReadPatternAlias(alias, out var bound, out var pattern) || !DistinctBindings(target, bound)
                || !IndependentVariables([ignored], target, bound) || !flow.Unchanged(before.Body, bound)
                || !IsUnaryEntryTest(before.Guard, AutoImportNames.IsPid, target)
                || pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || tuple.Items.Count != record.Count || !tag.Equals(record.Tag))
                return null;

            int position = -1;
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (IsEffectWildcard(tuple.Items[i]))
                    continue;

                if (position >= 0 || tuple.Items[i] is not MapPattern)
                    return null;

                position = i;
            }

            if (position < 1 || tuple.Items[position] is not MapPattern
                {
                    Fields: [
                    { Key: Expr.Literal { Value: Atom option }, Value: Erlang.Pattern.Literal expected }]
                }
                || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Call
                    {
                        Arguments: [Expr.Variable receiver, Expr.Call
                        {
                            Arguments: [Expr.RecordAccess source,
                        Expr.Variable version, Expr.Variable current]
                        } convert]
                    } dispatch,
                    Expr.Case
                    {
                        Value: Expr.RecordAccess table, Clauses: [
                        { Guard: null, Patterns: [MapPattern { Fields: [{ Key: Expr.Variable query, Value: var skip }] }], Body: var same },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable map], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call create }, var step,
                            Expr.Tuple
                                {
                                    Items: [Expr.Literal reply, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable prior,
                                        Fields: [
                                        {
                                            Value: Expr.Map
                                            {
                                                Base: Expr.Variable original, Fields: [
                                                {
                                                    Exact: false, Key: Expr.Variable index, Value: Expr.Tuple
                                                    {
                                                        Items: [
                                        Expr.Variable id, Expr.Variable value, Expr.Call initialize]
                                                    }
                                                }]
                                            } change
                                        } write]
                                    } update]
                                }]
                            }
                        }]
                    }]
                }
                || !IndependentMembers(
                    record,
                    key,
                    argument,
                    map,
                    token
                ) || receiver.Name != key.Name || version.Name != argument.Name
                || current.Name != state.Name || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(dispatch, out _)
                || query.Name != key.Name || !IsEffectWildcard(skip) || !flow.Unchanged(same, state)
                || ReadMemberRegistration(create, key) is not { } registration
                || UnusedValue(step) is not Expr.Call
                {
                    Arguments: [Expr.Variable destination,
                    Expr.Tuple { Items: [Expr.Literal marker, Expr.Call get, Expr.RecordAccess info] }]
                } send
                || !TryResolveOrdinaryCallTarget(send, out _) || !IsImmediateBif(get) || destination.Name != key.Name
                || prior.Name != state.Name || update.Name != record.Tag.Name || update.Arity != record.Count
                || write.Index != table.Index || original.Name != map.Name || index.Name != key.Name
                || id.Name != token.Name || value.Name != argument.Name
                || ReadCheckedMember(initialize, record) is not { Arguments: [Expr.RecordAccess seed] } method
                || !new[] { source, table, info, seed }.All(read => ReadsCheckedMember(read, record)))
                return null;

            return () =>
            {
                int sendRequest = Label();
                int absent = Label();
                int badMap = Label();
                EmitMemberRecordTest(flow);
                owner.EmitTuplePart(1, position, 0);
                EmitMapTypeTest(0, sendRequest);
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    sendRequest,
                    (option, XRegisterTag, 0)
                );
                owner.Op(ExactEqualTest, LabelTag, sendRequest);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected.Value);
                EmitProjectionTest(IsPid, 3, sendRequest);
                EmitMemberUnchanged(
                    flow,
                    XRegisterTag,
                    1,
                    null
                );
                Mark(sendRequest);
                EmitFrameAllocation(5, 5);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(4, 3);
                SaveOutgoingX(1, 4);
                owner.EmitTuplePart(1, source.Index, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
                var at = EmitBranchCall(convert, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(2, 0);
                at = EmitBranchCall(dispatch, at);
                EmitStackProjection(4, table.Index, 1);
                owner.Op(IsMap, LabelTag, absent);
                owner.Operand(YRegisterTag, 1);
                owner.Op(HasMapFields, LabelTag, absent);
                owner.Operand(YRegisterTag, 1);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 2);
                EmitMemberUnchanged(
                    flow,
                    YRegisterTag,
                    4,
                    5
                );
                Mark(absent);
                at = EmitMemberRegistration(
                    registration,
                    at,
                    YRegisterTag,
                    2
                );
                EmitOwnedRecordHeap(4, 1);
                EmitNullaryValue(get, 1);
                EmitSavedRecordField(4, info.Index, 2);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(marker.Value);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                SaveOutgoingX(0, 0);
                ReloadOutgoingY(2, 0);
                at = EmitBranchCall(send, at);
                EmitSavedRecordField(4, method.Index, 0);
                EmitSavedRecordField(4, seed.Index, 1);
                owner.EmitConstant(method.Method, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                at = EmitPreparedApply(
                    initialize,
                    1,
                    null,
                    at
                );
                owner.Op(IsMap, LabelTag, badMap);
                owner.Operand(YRegisterTag, 1);
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTagMatchTuple(
                    0,
                    (YRegisterTag, 0),
                    (YRegisterTag, 3),
                    (XRegisterTag, 0)
                );
                EmitSavedMapPut(1, 2);
                EmitOwnedRecordHeap(record.Count + 1 + 3, 1);
                EmitStackRecordUpdate(
                    record.Count,
                    4,
                    false,
                    (write.Index, XRegisterTag, 0, MapTypeBits)
                );
                EmitMatchPair(reply.Value);
                owner.EmitFrameReturn(5);
                Mark(badMap);
                BeamSourceLocation? line = change.FailureSourceLine == 0 ? null
                    : new(change.FailureSourceFile ?? location.File, change.FailureSourceLine);
                EmitRejectedMemberMap(1, 5, line == at ? null : line);
            };
        }
    }
}
