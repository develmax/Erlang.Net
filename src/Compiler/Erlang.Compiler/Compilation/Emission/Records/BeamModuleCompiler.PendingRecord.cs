using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Carry a pending child between input cells. Starting the next
        // child flushes its predecessor. Completing a child clears the
        // pending slot. Both routes transfer ownership exactly once.
        private bool TryEmitPendingRecordFold(FunctionDefinition function, int failure)
        {
            var rows = function.Clauses;
            if (recursiveClosure is not null || function.Arity != 3 || rows.Count < 9
                || rows[^5] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    { Items: [Erlang.Pattern.Variable bad], Tail: Erlang.Pattern.Variable ignoredTail },
                        Erlang.Pattern.Variable ignoredState, Erlang.Pattern.Variable ignoredChild],
                    Body: Expr.Call { Arguments: [var position, Expr.Tuple { Items: [var reason, Expr.Variable original] }] } reject
                }
                || !DistinctBindings(
                    bad,
                    ignoredTail,
                    ignoredState,
                    ignoredChild
                )
                || original.Name != bad.Name || !HasOrdinaryClosedTryTarget(reject)
                || !TryFoldSourceConstant(position, out var line) || !TryFoldSourceConstant(reason, out var message)
                || rows[^4].Patterns[2] is not Erlang.Pattern.Literal { Value: Atom absent }
                || ReadFoldGuard(rows[^4].Guard) is not { } empty)
            {
                return false;
            }

            var (name, width, listField) = (empty.Access.Name, empty.Access.Arity, empty.Access.Index);
            var groups = new Dictionary<(bool Pair, Atom Key), List<FoldEntryRow>>();
            foreach (var row in rows.SkipLast(5))
            {
                if (row.Patterns is not [Erlang.Pattern.List { Items: [var item], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable state, var marker]
                    || marker is not Erlang.Pattern.Variable
                        && !(marker is Erlang.Pattern.Literal literal && literal.Value.Equals(absent)))
                {
                    return false;
                }

                Erlang.Pattern.Variable? payload = null;
                Atom key;
                if (item is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] })
                {
                    payload = value;
                    key = tag;
                }
                else if (item is Erlang.Pattern.Literal { Value: Atom scalar })
                {
                    key = scalar;
                }
                else
                {
                    return false;
                }

                var cell = new FoldEntryRow(
                    row,
                    state,
                    tail,
                    payload,
                    marker as Erlang.Pattern.Variable
                );
                if (!cell.Distinct())
                {
                    return false;
                }

                if (!groups.TryGetValue((payload is not null, key), out var alternatives))
                {
                    alternatives = [];
                    groups.Add((payload is not null, key), alternatives);
                }

                alternatives.Add(cell);
            }

            var childSeeds = groups.Values.SelectMany(g => g).Where(row => row.Extra is null).ToArray();
            if (childSeeds.Length == 0 || childSeeds[0].Clause.Body is not Expr.Sequence
                { Items: [Expr.Match { Value: Expr.RecordConstruction { Definition: var child } }, _] })
            {
                return false;
            }

            int childWidth = child.Fields.Count + 1;
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var atoms = new HashSet<int>();
            var data = new HashSet<int>();
            var failures = new List<Action>();
            var pairs = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            var scalars = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            foreach (var (key, group) in groups)
            {
                Action<int>? emit = key.Pair
                    ? group[0].Extra is null ? ReadTransfer(group, false)
                        : group[0].Clause.Guard is Expr.Binary { Left: Expr.Binary { Operator: ErlangOperators.ExactNotEqual } }
                            ? ReadTransfer(group, true) : ReadChoices(group)
                    : ReadFlag(group);
                if (emit is null)
                {
                    return false;
                }

                (key.Pair ? pairs : scalars).Add(key.Key, emit);
            }

            if (pairs.Count < 2 || scalars.Count < 2 || atoms.Overlaps(data) || atoms.Contains(listField) || data.Contains(listField)
                || ReadEnd(false) is not { } finish || ReadEnd(true) is not { } flush
                || !HasFreshFoldEntries(
                    function,
                    1,
                    name,
                    width,
                    edges,
                    seed => TryFoldSourceConstant(RecordExpressions.Create(seed).Items[listField], out var initial)
                        && initial.Equals(empty.Empty)
                        && atoms.All(i => TryFoldSourceConstant(RecordExpressions.Create(seed).Items[i], out var v) && v is Atom),
                    (caller, call) => ReadTransferredFoldInput(caller, call, 2) is Expr.Literal value && value.Value.Equals(absent)
                ))
            {
                return false;
            }

            int scalarLabel = Label();
            int miss = Label();
            int end = Label();
            int pending = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.Op(IsTuple, LabelTag, scalarLabel);
            owner.Operand(XRegisterTag, 3);
            owner.Op(TestArity, LabelTag, miss);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(3, 0, 4);
            owner.EmitTuplePart(3, 1, 5);
            Dispatch(4, pairs);
            Mark(scalarLabel);
            Dispatch(3, scalars);
            Mark(miss);
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(message);
            owner.Operand(XRegisterTag, 3);
            owner.EmitConstant(line, 0);
            EmitPreparedTail(reject, location);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitAtomTest(
                2,
                absent.Name,
                pending,
                AtomTypeBits | TupleTypeBits
            );
            finish();
            Mark(pending);
            flush();
            foreach (var emit in failures)
            {
                emit();
            }

            return true;

            void Dispatch(int register, SortedDictionary<Atom, Action<int>> table)
            {
                var labels = table.Keys.Reverse().ToDictionary(k => k, _ => Label());
                owner.EmitMembershipSelect(register, miss, table.Keys.Select(k => ((Term)k, labels[k])));
                foreach (var (key, emit) in table.Reverse())
                {
                    Mark(labels[key]);
                    emit(miss);
                }
            }

            bool Recur(Expr.Call next) => HasOrdinaryClosedTryTarget(next) && next.Function == function.Name
                && next.Arguments.Count == 3 && edges.Add(next);

            bool Reads(Expr.RecordAccess read, Erlang.Pattern.Variable state) =>
                IsFoldField(
                    read,
                    state.Name,
                    name,
                    width
                ) && read.Index == listField;

            bool Empty(Expr? guard, Erlang.Pattern.Variable state) => ReadFoldGuard(guard) is { } test
                && Reads(test.Access, state) && test.Empty.Equals(empty.Empty);

            bool Writes(Expr.RecordUpdate write, Erlang.Pattern.Variable state) => write.Name == name && write.Arity == width
                && write.Value is Expr.Variable value && value.Name == state.Name;

            Action<int>? ReadFlag(List<FoldEntryRow> group)
            {
                var row = group[0];
                var both = row.Clause.Guard as Expr.Binary;
                if (row.Extra is null || ReadFoldGuard(group.Count == 1 ? row.Clause.Guard : both?.Left) is not { } test
                    || !IsFoldField(
                        test.Access,
                        row.State.Name,
                        name,
                        width
                    )
                    || row.Clause.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.RecordUpdate
                            { Fields: [{ Value: Expr.Literal { Value: Atom literal } } field] } write
                        }, Expr.Call recur]
                    }
                    || !row.Distinct(next) || !Writes(write, row.State) || field.Index != test.Access.Index
                    || !MatchesVariables(
                        recur.Arguments,
                        row.Tail,
                        next,
                        row.Extra
                    ) || !Recur(recur))
                {
                    return null;
                }

                atoms.Add(field.Index);
                Action? skip = null;
                Action<int>? second = null;
                if (group.Count != 1)
                {
                    if (group.Count != 2 || both?.Operator != ErlangOperators.AndAlso || ReadFoldGuard(both.Right) is not { } additional
                        || !IsFoldField(
                            additional.Access,
                            row.State.Name,
                            name,
                            width
                        )
                        || group[1] is not { Extra: { } other, Clause.Body: Expr.Call forward } alt
                        || ReadFoldGuard(alt.Clause.Guard) is not { } repeated || !repeated.Empty.Equals(test.Empty)
                        || !IsFoldField(
                            repeated.Access,
                            alt.State.Name,
                            name,
                            width
                        ) || repeated.Access.Index != field.Index
                        || !MatchesVariables(
                            forward.Arguments,
                            alt.Tail,
                            alt.State,
                            other
                        ) || !Recur(forward))
                    {
                        return null;
                    }

                    second = failed =>
                    {
                        owner.EmitTuplePart(1, additional.Access.Index, 3);
                        owner.EmitAtomTest(3, additional.Empty.Name, failed);
                    };
                    skip = () => EmitPreparedTail(forward, location);
                }

                return failed =>
                {
                    owner.EmitTuplePart(1, field.Index, 4);
                    owner.EmitAtomTest(
                        4,
                        test.Empty.Name,
                        failed,
                        AtomTypeBits
                    );
                    int pass = skip is null ? 0 : Label();
                    second?.Invoke(pass);
                    EmitOwnedRecordHeap(width + 1, 3);
                    EmitFoldRecordSet(
                        width,
                        1,
                        1,
                        field.Index,
                        () => owner.LiteralOperand(literal)
                    );
                    EmitPreparedTail(recur, location);
                    if (skip is not null)
                    {
                        Mark(pass);
                        skip();
                    }
                };
            }

            Action<int>? ReadChoices(List<FoldEntryRow> group)
            {
                var alternatives = new List<Action<int>>();
                foreach (var row in group)
                {
                    if (row.Extra is null || row.Clause.Body is not Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable next, Value: Expr.Case
                                { Value: Expr.Variable selected, Clauses: { Count: >= 2 } branches } choice
                            }, Expr.Call recurse]
                        }
                        || selected.Name != row.Value!.Name || !MatchesVariables(
                            recurse.Arguments,
                            row.Tail,
                            next,
                            row.Extra
                        )
                        || !Recur(recurse) || !row.Distinct(next))
                    {
                        return null;
                    }

                    var keys = new SortedSet<Atom>(AtomDispatchOrder);
                    (int Index, int Other, Atom? Reset)? update = null;
                    foreach (var branch in branches)
                    {
                        if (branch is not
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload]
                                }],
                                Body: Expr.RecordUpdate { Fields: [.., { Value: Expr.Variable variable } field] } write
                            }
                            || !keys.Add(key) || !row.Distinct(next, payload) || !Writes(write, row.State)
                            || variable.Name != payload.Name || write.Fields.Count > 2)
                        {
                            return null;
                        }

                        int other = -1;
                        Atom? reset = null;
                        if (write.Fields.Count == 2)
                        {
                            if (write.Fields[0].Value is not Expr.Literal { Value: Atom constant })
                            {
                                return null;
                            }

                            reset = constant;
                            other = write.Fields[0].Index;
                            atoms.Add(other);
                        }

                        if (update is { } old && !old.Equals((field.Index, other, reset)))
                        {
                            return null;
                        }

                        update = (field.Index, other, reset);
                        data.Add(field.Index);
                    }

                    if (update is not { } change)
                    {
                        return null;
                    }

                    var checks = new List<(int Index, Atom Expected)>();

                    bool Check(Expr? expression)
                    {
                        if (expression is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                        {
                            return Check(both.Left) && Check(both.Right);
                        }

                        if (ReadFoldGuard(expression) is not { } test || !IsFoldField(
                            test.Access,
                            row.State.Name,
                            name,
                            width
                        ))
                        {
                            return false;
                        }

                        checks.Add((test.Access.Index, test.Empty));

                        return true;
                    }

                    if (!Check(row.Clause.Guard))
                    {
                        return null;
                    }

                    alternatives.Add(failed =>
                    {
                        foreach (var check in checks)
                        {
                            owner.EmitTuplePart(1, check.Index, 4);
                            owner.EmitAtomTest(
                                4,
                                check.Expected.Name,
                                failed,
                                atoms.Contains(check.Index) ? AtomTypeBits : 0
                            );
                        }

                        int invalid = Label();
                        int set = Label();
                        failures.Add(() => EmitBinaryCaseFailure(choice, invalid, 5));
                        owner.EmitTupleCheck(5, 2, invalid);
                        owner.EmitTuplePart(5, 0, 3);
                        owner.EmitMembershipSelect(3, invalid, keys.Select(k => ((Term)k, set)));
                        Mark(set);
                        EmitOwnedRecordHeap(width + 1, 6);
                        owner.EmitTuplePart(5, 1, 3);
                        (int, Action)? extra = change.Reset is { } literal
                            ? (change.Other, () => owner.LiteralOperand(literal)) : null;
                        EmitFoldRecordSet(
                            width,
                            1,
                            1,
                            change.Index,
                            () => owner.Operand(XRegisterTag, 3),
                            additional: extra
                        );
                        EmitPreparedTail(recurse, location);
                    });
                }

                return failed =>
                {
                    for (int i = 0; i < alternatives.Count; i++)
                    {
                        bool last = i == alternatives.Count - 1;
                        int next = last ? failed : Label();
                        alternatives[i](next);
                        if (!last)
                        {
                            Mark(next);
                        }
                    }
                };
            }

            Action<int>? ReadTransfer(List<FoldEntryRow> group, bool complete)
            {
                int offset = complete ? 0 : 1;
                if (group.Count != offset + 2)
                {
                    return null;
                }

                Action? create = null;
                if (!complete)
                {
                    var row = group[0];
                    if (row.Extra is not null || row.Clause.Guard is not null
                        || row.Clause.Body is not Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable added, Value: Expr.RecordConstruction record },
                            Expr.Call recur]
                        } || record.Definition.Name != child.Name || record.Definition.Fields.Count + 1 != childWidth
                        || ReadInjectedRecord(record, row.Value!.Name) is not { } construct || !row.Distinct(added)
                        || !MatchesVariables(
                            recur.Arguments,
                            row.Tail,
                            row.State,
                            added
                        ) || !Recur(recur))
                    {
                        return null;
                    }

                    create = () =>
                    {
                        EmitOwnedRecordHeap(childWidth + 1, 6);
                        construct(2, 5);
                        EmitPreparedTail(recur, location);
                    };
                }

                var paths = new List<Action>();
                for (int i = 0; i < 2; i++)
                {
                    var row = group[i + offset];
                    var guard = row.Clause.Guard;
                    if (row.Extra is not { } held || row.Clause.Body is not Expr.Sequence sequence
                        || sequence.Items.Count != i + 3 || sequence.Items[^1] is not Expr.Call recur || !Recur(recur))
                    {
                        return null;
                    }

                    if (complete)
                    {
                        if (guard is not Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso,
                                Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactNotEqual,
                                    Left: Expr.Variable checkedValue, Right: Expr.Literal marker
                                }, Right: var condition
                            }
                            || checkedValue.Name != held.Name || !marker.Value.Equals(absent))
                        {
                            return null;
                        }

                        guard = condition;
                    }

                    if (i == 0 && !Empty(guard, row.State))
                    {
                        return null;
                    }

                    var locals = new List<Erlang.Pattern.Variable>();
                    Erlang.Pattern.Variable? before = null;
                    if (i != 0)
                    {
                        if (sequence.Items[0] is not Expr.Match { Pattern: Erlang.Pattern.Variable previous, Value: Expr.RecordAccess read }
                            || !Reads(read, row.State)
                            || (complete ? guard is not Expr.Call
                            {
                                Function: AutoImportNames.IsList,
                                Arguments: [Expr.RecordAccess tested]
                            } test || !owner.ResolvesErlangBif(test)
                                || !Reads(tested, row.State) : guard is not null))
                        {
                            return null;
                        }

                        before = previous;
                        locals.Add(previous);
                    }

                    if (sequence.Items[complete ? i + 1 : i] is not Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated,
                            Value: Expr.RecordUpdate
                            {
                                Fields: [
                                {
                                    Value: Expr.List
                                    { Items: [Expr.Variable item], Tail: var suffix }
                                } field]
                            } write
                        }
                        || !Writes(write, row.State) || field.Index != listField
                        || (before is null ? suffix is not null : suffix is not Expr.Variable old || old.Name != before.Name))
                    {
                        return null;
                    }

                    locals.Add(updated);
                    Action? change = null;
                    Action? replace = null;
                    if (complete)
                    {
                        if (sequence.Items[i] is not Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable changed, Value: Expr.RecordUpdate
                                { Value: Expr.Variable source, Fields: [{ Value: Expr.Variable payload } set] } apply
                            }
                            || source.Name != held.Name || apply.Name != child.Name || apply.Arity != childWidth
                            || payload.Name != row.Value!.Name || changed.Name != item.Name
                            || !MatchesVariables(recur.Arguments.Take(2).ToArray(), row.Tail, updated)
                            || recur.Arguments[2] is not Expr.Literal clear || !clear.Value.Equals(absent))
                        {
                            return null;
                        }

                        locals.Add(changed);
                        change = () => EmitFoldRecordSet(
                            childWidth,
                            2,
                            2,
                            set.Index,
                            () => owner.Operand(XRegisterTag, 5)
                        );
                        replace = () => owner.EmitConstant(absent, 2);
                    }
                    else
                    {
                        if (sequence.Items[i + 1] is not Expr.Match
                            { Pattern: Erlang.Pattern.Variable added, Value: Expr.RecordConstruction record }
                            || record.Definition.Name != child.Name || record.Definition.Fields.Count + 1 != childWidth
                            || ReadInjectedRecord(record, row.Value!.Name) is not { } construct || held.Name != item.Name
                            || !MatchesVariables(
                                recur.Arguments,
                                row.Tail,
                                updated,
                                added
                            ))
                        {
                            return null;
                        }

                        locals.Add(added);
                        replace = () => construct(2, 5);
                    }

                    if (!row.Distinct(locals.ToArray()))
                    {
                        return null;
                    }

                    paths.Add(() =>
                    {
                        EmitOwnedRecordHeap(width + childWidth + 2 + ConsHeapWords, 6);
                        change?.Invoke();
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 2), before is null ? null : 3, 2);
                        EmitFoldRecordSet(
                            width,
                            1,
                            1,
                            listField,
                            () => owner.EmitTypedRegister(2, ConsTypeBits)
                        );
                        replace();
                        EmitPreparedTail(recur, location);
                    });
                }

                return failed =>
                {
                    if (create is not null)
                    {
                        int active = Label();
                        owner.EmitAtomTest(
                            2,
                            absent.Name,
                            active,
                            AtomTypeBits | TupleTypeBits
                        );
                        create();
                        Mark(active);
                    }
                    else
                    {
                        owner.Op(ExactNotEqualTest, LabelTag, failed);
                        owner.EmitTypedRegister(2, AtomTypeBits | TupleTypeBits);
                        owner.LiteralOperand(absent);
                    }

                    int append = Label();
                    owner.EmitTuplePart(1, listField, 3);
                    owner.EmitAtomTest(
                        3,
                        empty.Empty.Name,
                        append,
                        AtomTypeBits | ConsTypeBits
                    );
                    paths[0]();
                    Mark(append);
                    paths[1]();
                };
            }

            Action? ReadEnd(bool active)
            {
                var first = rows[^(active ? 2 : 4)];
                var second = rows[^(active ? 1 : 3)];
                if (first.Patterns is not [var nil, Erlang.Pattern.Variable a, var flag]
                    || second.Patterns is not [var end, Erlang.Pattern.Variable b, var held]
                    || !IsEmptyListPattern(nil) || !IsEmptyListPattern(end)
                    || !Empty(first.Guard, a) || second.Guard is not null
                    || second.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable list, Value: Expr.RecordAccess read },
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call reverse },
                        Expr.RecordUpdate { Fields: [{ Value: Expr.Variable items } field] } write]
                    }
                    || !Reads(read, b) || !IsListReverse(reverse) || !Writes(write, b)
                    || field.Index != listField || items.Name != result.Name)
                {
                    return null;
                }

                if (active)
                {
                    if (flag is not Erlang.Pattern.Variable x || !DistinctBindings(a, x)
                        || first.Body is not Expr.RecordUpdate
                        { Fields: [{ Value: Expr.List { Items: [Expr.Variable current], Tail: null } } set] } store
                        || !Writes(store, a) || set.Index != listField || current.Name != x.Name
                        || held is not Erlang.Pattern.Variable y || !DistinctBindings(
                            b,
                            y,
                            list,
                            result
                        )
                        || reverse.Arguments[0] is not Expr.List { Items: [Expr.Variable v], Tail: Expr.Variable old }
                        || v.Name != y.Name || old.Name != list.Name)
                    {
                        return null;
                    }
                }
                else if (flag is not Erlang.Pattern.Literal one || held is not Erlang.Pattern.Literal two
                    || !one.Value.Equals(absent) || !two.Value.Equals(absent)
                    || first.Body is not Expr.Variable unchanged || unchanged.Name != a.Name || IsWildcard(a)
                    || !DistinctBindings(b, list, result) || !MatchesVariables(reverse.Arguments, list))
                {
                    return null;
                }

                return () =>
                {
                    int more = Label();
                    owner.EmitTuplePart(1, listField, 0);
                    owner.EmitAtomTest(
                        0,
                        empty.Empty.Name,
                        more,
                        AtomTypeBits | ConsTypeBits
                    );
                    if (active)
                    {
                        EmitOwnedRecordHeap(width + 1 + ConsHeapWords, 3);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 0);
                        EmitFoldRecordSet(
                            width,
                            1,
                            0,
                            listField,
                            () => owner.EmitTypedRegister(0, ConsTypeBits)
                        );
                    }
                    else
                    {
                        owner.MoveToX0(XRegisterTag, 1);
                    }

                    owner.instructions.WriteByte(Return);
                    Mark(more);
                    EmitFrameAllocation(active ? 3 : 2, 1, active ? ConsHeapWords : 0);
                    SaveOutgoingX(1, 0);
                    if (active)
                    {
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
                    }

                    EmitBranchCall(reverse, location);
                    EmitOwnedRecordHeap(width + 1, 1);
                    EmitFoldRecordSet(
                        width,
                        0,
                        0,
                        listField,
                        () => owner.EmitTypedRegister(0, ConsTypeBits),
                        YRegisterTag
                    );
                    owner.EmitFrameReturn(1);
                };
            }
        }
    }
}
