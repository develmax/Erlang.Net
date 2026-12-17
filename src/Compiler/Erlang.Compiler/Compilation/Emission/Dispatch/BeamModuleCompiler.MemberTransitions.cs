using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadNestedEventGroup(List<Clause> rows, MemberDispatch flow)
        {
            Atom? common = null;
            var groups = new SortedDictionary<Atom, Action>(MapKeyOrder);
            foreach (var row in rows)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal { Value: Atom kind }] },
                    Erlang.Pattern.Variable key, Erlang.Pattern.Literal test, var peer, var ignored]
                        }, var input]
                    }
                    || common is not null && !common.Equals(tag) || IsWildcard(key))
                    return null;

                common = tag;
                Action emit;
                if (input is Erlang.Pattern.Variable state && row.Body is Expr.Tuple { Items: [Expr.Literal marker, Expr.Call call] }
                    && DistinctBindings(key, state) && IndependentVariables([peer, ignored], key, state)
                    && MatchesVariables(call.Arguments, key, state) && TryResolveOrdinaryCallTarget(call, out _))
                {
                    emit = () =>
                    {
                        EmitFrameAllocation(4, 0);
                        owner.MoveToX0(XRegisterTag, 3);
                        EmitBranchCall(call, location);
                        EmitOwnedRecordHeap(3, 1);
                        EmitMatchPair(marker.Value);
                        owner.EmitFrameReturn(0);
                    };
                }
                else if (peer is Erlang.Pattern.Variable target && ReadEventRecord(input) is { Alias: not null } record
                    && flow.Matches(record) && ReadMemberRemoval(
                        flow,
                        record,
                        key,
                        target,
                        ignored,
                        row.Body
                    ) is { } remove)
                    emit = remove;
                else
                    return null;

                if (!groups.TryAdd(
                    kind,
                    () =>
                {
                    owner.Op(ExactEqualTest, LabelTag, flow.Otherwise);
                    owner.Operand(XRegisterTag, 4);
                    owner.LiteralOperand(test.Value);
                    emit();
                }
                ))
                    return null;
            }

            if (common is null || groups.Count < 2)
                return null;

            return () =>
            {
                owner.EmitTuplePart(0, 0, 2);
                EmitDetailRecordTest(
                    2,
                    2,
                    common,
                    flow.Otherwise
                );
                owner.EmitTuplePart(2, 1, 2);
                owner.EmitTuplePart(0, 1, 3);
                owner.EmitTuplePart(0, 2, 4);
                EmitMemberTags(groups, flow);
            };
        }

        private void EmitMemberTags(SortedDictionary<Atom, Action> groups, MemberDispatch flow)
        {
            var labels = groups.Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
            EmitLiteralBranches(2, flow.Otherwise, labels.Select(row => ((Term)row.Key, row.Target)).ToArray());
            foreach (var row in labels.Reverse())
            {
                Mark(row.Target);
                row.Value();
            }
        }

        private Action? ReadMemberRemoval(
            MemberDispatch flow,
            EventRecord record,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable peer,
            Erlang.Pattern ignored,
            Expr body
        )
        {
            if (record.Alias is not { } state || body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: MapModuleNames.Module,
                        Function: MapModuleNames.Take, DynamicRemote: false, Arguments: [Expr.Variable who, Expr.RecordAccess map]
                    } take, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable expected, var unused, Erlang.Pattern.Variable item] },
                        Erlang.Pattern.Variable rest]
                        }], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call delta },
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call notify }, var response]
                        }
                    },
                    { Guard: null, Patterns: [var skip], Body: var same }]
                }
                || !IndependentMembers(
                    record,
                    key,
                    peer,
                    item,
                    rest,
                    changed,
                    result
                ) || expected.Name != key.Name || peer.Name != who.Name
                || !IndependentVariables(
                    [ignored, unused],
                    key,
                    peer,
                    item,
                    rest,
                    changed,
                    result,
                    state
                )
                || new[] { ignored, unused }.OfType<Erlang.Pattern.Variable>().Any(v => record.Fields.ContainsKey(v.Name))
                || !IsEffectWildcard(skip) || !flow.Unchanged(same, state) || !ReadsCheckedMember(map, record)
                || ReadCheckedMember(delta, record) is not { Arguments: [Expr.Variable old, Expr.Call setup] } difference || old.Name != item.Name
                || ReadCheckedMember(setup, record) is not { Arguments: [Expr.RecordAccess seed] } initial || !ReadsCheckedMember(seed, record)
                || ReadProjectedNotification(
                    notify,
                    record,
                    peer,
                    changed
                ) is not { } report
                || initial.Index != difference.Index || report.Method.Index != difference.Index
                || ReadMemberPairWrite(
                    response,
                    record,
                    result,
                    rest
                ) is not { } write)
                return null;

            return () =>
            {
                int miss = Label();
                EmitMemberRecordTest(flow);
                EmitFrameAllocation(4, 5);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(3, 3);
                SaveOutgoingX(1, 4);
                owner.EmitTuplePart(1, map.Index, 1);
                SaveRequestField(0, 3, 2);
                ReloadOutgoingY(2, 0);
                var at = EmitBranchCall(take, location);
                owner.Op(IsTuple, LabelTag, miss);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
                owner.EmitTuplePart(0, 0, 1);
                SaveRequestField(0, 1, 1);
                EmitTupleArityGuard(1, 3, miss);
                owner.EmitTuplePart(1, 0, 0);
                SaveRequestField(1, 2, 0);
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 3);
                EmitStackProjection(4, difference.Index, 3);
                EmitSavedRecordField(4, seed.Index, 0);
                owner.EmitConstant(initial.Method, 2);
                ReloadOutgoingY(3, 1);
                at = EmitPreparedApply(
                    setup,
                    1,
                    null,
                    at
                );
                ReloadOutgoingY(3, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(difference.Method, 3);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 4);
                at = EmitPreparedApply(
                    delta,
                    2,
                    null,
                    at
                );
                EmitProjectedNotification(
                    report,
                    at,
                    1,
                    3,
                    2,
                    4,
                    2
                );
                EmitMemberPairWrite(
                    record,
                    write,
                    2,
                    1,
                    (XRegisterTag, 0),
                    (YRegisterTag, 0)
                );
                Mark(miss);
                EmitMemberUnchanged(
                    flow,
                    YRegisterTag,
                    4,
                    5
                );
            };
        }

        private sealed record MemberRegistration(Expr.Call Call, Term Kind, Term Flags);

        private MemberRegistration? ReadMemberRegistration(Expr.Call call, Erlang.Pattern.Variable target)
        {
            if (call is not { DynamicRemote: false, Arguments: [var first, Expr.Variable peer, var last] } || target.Name != peer.Name
                || !TryResolveOrdinaryCallTarget(call, out _) && !(call.Function == AutoImportNames.Monitor && owner.ResolvesErlangBif(call))
                || !TryFoldSourceConstant(first, out var kind) || !TryFoldSourceConstant(last, out var flags))
                return null;

            return new(call, kind, flags);
        }

        private BeamSourceLocation EmitMemberRegistration(
            MemberRegistration start,
            BeamSourceLocation previous,
            int tag,
            int register
        )
        {
            owner.MoveRegister(
                tag,
                register,
                XRegisterTag,
                1
            );
            owner.EmitConstant(start.Flags, 2);
            owner.EmitConstant(start.Kind, 0);

            return EmitBranchCall(start.Call, previous);
        }

        private void EmitRejectedMemberMap(int slot, int frame, BeamSourceLocation? at)
        {
            EmitBadMapTuple(slot, YRegisterTag);
            if (at is { } line)
                owner.EmitLine(line);

            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, frame);
        }

        private Action? ReadIndexedReplacement(Clause clause, MemberDispatch flow)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                    Erlang.Pattern.Variable peer, Erlang.Pattern.Variable version, Erlang.Pattern.Variable input]
                    }, var head],
                    Body: Expr.Case
                    {
                        Value: Expr.Match { Pattern: Erlang.Pattern.Variable table, Value: Expr.RecordAccess map }, Clauses: [
                        {
                            Guard: null, Patterns: [MapPattern
                            {
                                Fields: [
                                    {
                                        Key: Expr.Variable key, Value: Erlang.Pattern.Tuple
                                        {
                                            Items: [
                            Erlang.Pattern.Variable id, var ignored, Erlang.Pattern.Variable old]
                                        }
                                    }]
                            }], Body: Expr.Sequence present
                        },
                        {
                            Guard: null, Patterns: [var unused], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable fresh, Value: Expr.Call create }, ..]
                            } missing
                        }]
                    }
                }
                || ReadEventRecord(head) is not { Alias: not null } record || !flow.Matches(record)
                || !ReadsCheckedMember(map, record) || !IsEffectWildcard(unused) || key.Name != peer.Name
                || !IndependentMembers(
                    record,
                    peer,
                    version,
                    input,
                    table,
                    id,
                    old
                ) || !IndependentMembers(
                    record,
                    peer,
                    version,
                    input,
                    table,
                    fresh
                )
                || !IndependentVariables(
                    [ignored],
                    peer,
                    version,
                    input,
                    table,
                    id,
                    old,
                    record.Alias
                )
                || ignored is Erlang.Pattern.Variable v && record.Fields.ContainsKey(v.Name)
                || ReadMemberRegistration(create, peer) is not { } registration)
                return null;

            int receiver = -1;
            if (ReadPath(present, id, old) is not { } found || ReadPath(missing, fresh, null) is not { } fallback)
                return null;

            return () =>
            {
                int absent = Label();
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, tag.Name, flow.Otherwise);
                EmitMemberRecordTest(flow);
                owner.EmitTuplePart(1, receiver, 2);
                owner.EmitTuplePart(1, map.Index, 3);
                owner.EmitTuplePart(0, 1, 4);
                owner.EmitTuplePart(0, 2, 5);
                owner.EmitTuplePart(0, 3, 0);
                EmitMapTypeTest(3, absent);
                EmitVariableMapProjection(
                    absent,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    6
                );
                EmitTupleArityGuard(6, 3, absent);
                found();
                Mark(absent);
                fallback();
            };

            Action? ReadPath(Expr.Sequence path, Erlang.Pattern.Variable token, Erlang.Pattern.Variable? prior)
            {
                bool known = prior is not null;
                if (path.Items.Count != (known ? 4 : 5) || path.Items is not [..,
                        Expr.Match { Pattern: Erlang.Pattern.Variable delta, Value: Expr.Call compute },
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call notify },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable updated, Value: Expr.Map
                        {
                            Base: Expr.Variable basis, Fields: [
                            { Exact: false, Key: Expr.Variable index, Value: Expr.Tuple tuple }]
                        } change
                    } assign, var response]
                    || basis.Name != table.Name || index.Name != peer.Name || !MatchesVariables(
                        tuple.Items,
                        token,
                        version,
                        input
                    )
                    || !IndependentMembers(
                        record,
                        peer,
                        version,
                        input,
                        table,
                        token,
                        delta,
                        value,
                        updated
                    )
                    || known && (!IndependentVariables(
                        [ignored],
                        prior!,
                        token,
                        delta,
                        value,
                        updated
                    ))
                    || ReadCheckedMember(compute, record) is not { Arguments: [var initial, Expr.Variable last] } difference
                    || input.Name != last.Name || ReadProjectedNotification(
                        notify,
                        record,
                        peer,
                        delta
                    ) is not { } report
                    || report.Method.Index != difference.Index || receiver >= 0 && receiver != difference.Index
                    || ReadMemberPairWrite(
                        response,
                        record,
                        value,
                        updated
                    ) is not { } write)
                    return null;

                receiver = difference.Index;
                CheckedMember? setup = null;
                int seed = 0;
                if (known)
                {
                    if (initial is not Expr.Variable first || first.Name != prior!.Name)
                        return null;
                }
                else if (initial is Expr.Call nested && ReadCheckedMember(nested, record) is { Arguments: [Expr.RecordAccess read] } method
                    && method.Index == receiver && ReadsCheckedMember(read, record))
                {
                    seed = read.Index;
                    setup = method;
                }
                else
                    return null;

                return () =>
                {
                    EmitFrameAllocation(known ? 7 : 6, 7);
                    if (!known)
                        EmitFrameInitialization(0, 1);

                    SaveOutgoingX(3, 1);
                    SaveOutgoingX(2, 2);
                    SaveOutgoingX(4, 3);
                    SaveOutgoingX(5, 4);
                    SaveOutgoingX(0, 5);
                    SaveOutgoingX(1, 6);
                    var at = location;
                    if (setup is null)
                    {
                        SaveRequestField(6, 0, 0);
                        owner.EmitTuplePart(6, 2, 0);
                    }
                    else
                    {
                        at = EmitMemberRegistration(
                            registration,
                            at,
                            XRegisterTag,
                            4
                        );
                        EmitSavedRecordField(6, seed, 1);
                        SaveOutgoingX(0, 0);
                        owner.EmitConstant(setup.Method, 2);
                        owner.MoveToX0(XRegisterTag, 1);
                        ReloadOutgoingY(2, 1);
                        at = EmitPreparedApply(
                            setup.Call,
                            1,
                            null,
                            at
                        );
                        ReloadOutgoingY(2, 2);
                    }

                    owner.EmitConstant(difference.Method, 3);
                    ReloadOutgoingY(5, 1);
                    at = EmitPreparedApply(
                        compute,
                        2,
                        null,
                        at
                    );
                    int drop = known ? 1 : 0;
                    EmitProjectedNotification(
                        report,
                        at,
                        3,
                        6,
                        2,
                        7,
                        drop
                    );
                    int badMap = known ? 0 : Label();
                    if (!known)
                    {
                        owner.Op(IsMap, LabelTag, badMap);
                        owner.Operand(YRegisterTag, 1);
                    }

                    EmitOwnedRecordHeap(4, 1);
                    owner.EmitTagMatchTuple(
                        1,
                        (YRegisterTag, known ? 1 : 0),
                        (YRegisterTag, 4 - drop),
                        (YRegisterTag, 5 - drop)
                    );
                    EmitMapInstruction(
                        false,
                        0,
                        1 - drop,
                        2,
                        1,
                        destination: 1,
                        sourceTag: YRegisterTag
                    );
                    owner.Operand(YRegisterTag, 3 - drop);
                    owner.Operand(XRegisterTag, 1);
                    EmitMemberPairWrite(
                        record,
                        write,
                        7 - drop,
                        2,
                        (XRegisterTag, 0),
                        (XRegisterTag, 1)
                    );
                    if (!known)
                    {
                        Mark(badMap);
                        EmitRejectedMemberMap(
                            1,
                            7,
                            change.FailureSourceLine != 0
                            ? new(change.FailureSourceFile ?? location.File, change.FailureSourceLine)
                            : new(assign.PreprocessorFile ?? location.File, assign.SourceLine)
                        );
                    }
                };
            }
        }
    }
}
