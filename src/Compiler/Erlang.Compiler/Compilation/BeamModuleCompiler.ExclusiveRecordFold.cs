using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitFoldRecordSet(
            int width,
            int source,
            int destination,
            int field,
            Action value,
            int inputTag = XRegisterTag,
            int outputTag = XRegisterTag,
            bool owned = true,
            (int Field, Action Value)? additional = null
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern(owned ? UniqueRecordUpdateHint : RecordCopyHint));
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.EmitTypedRegister(source, TupleTypeBits, registerTag: inputTag);
            owner.Operand(outputTag, destination);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, additional.HasValue ? 4 : 2);
            if (additional is { } before && before.Field < field)
            {
                owner.Operand(BeamWire.UnsignedTag, before.Field + 1);
                before.Value();
            }

            owner.Operand(BeamWire.UnsignedTag, field + 1);
            value();
            if (additional is { } after && after.Field > field)
            {
                owner.Operand(BeamWire.UnsignedTag, after.Field + 1);
                after.Value();
            }
        }

        // Every entry must either allocate a fresh record or transfer
        // the current accumulator along a checked recursive edge. A
        // right tag and arity alone do not establish unique ownership.
        private static Expr? ReadTransferredFoldInput(FunctionDefinition caller, Expr.Call call, int column)
        {
            if (call.Arguments[column] is not Expr.Variable variable)
            {
                return call.Arguments[column];
            }

            if (caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } clause
                || clause.Patterns.SelectMany(Semantics.Variables).Contains(variable.Name))
            {
                return null;
            }

            // After inlining the final call still belongs to the sequence
            // which created its argument, not necessarily the outer body.
            var nodes = LocalFunctionEntries.Walk(clause.Body).ToArray();
            if (nodes.OfType<Expr.Sequence>().Where(sequence => sequence.Items.Count > 0
                    && ReferenceEquals(sequence.Items[^1], call)).ToArray() is not [var body]
                || body.Items.SkipLast(1).OfType<Expr.Match>().Where(match =>
                    match.Pattern is Erlang.Pattern.Variable local && local.Name == variable.Name).ToArray() is not [var match]
                || nodes.OfType<Expr.Variable>().Count(v => v.Name == variable.Name) != 1
                || nodes.OfType<Expr.Match>().Count(item => Semantics.Variables(item.Pattern).Contains(variable.Name)) != 1
                || nodes.Any(item => item is Expr.Try or Expr.Receive or Expr.Fun or Expr.ListComprehension
                    or Expr.MapComprehension or Expr.BinaryComprehension
                    || item is Expr.Case choice && choice.Clauses.SelectMany(c => c.Patterns)
                        .SelectMany(Semantics.Variables).Contains(variable.Name)))
            {
                return null;
            }

            return match.Value;
        }

        private bool HasFreshFoldEntries(
            FunctionDefinition function,
            int column,
            string record,
            int width,
            HashSet<Expr.Call> backEdges,
            Func<Expr.RecordConstruction, bool>? accepts = null,
            Func<FunctionDefinition, Expr.Call, bool>? acceptsEntry = null
        )
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            bool seeded = false;
            bool valid = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (caller.Name == function.Name && caller.Arity == function.Arity)
                {
                    return backEdges.Contains(call);
                }

                var seed = ReadTransferredFoldInput(caller, call, column);
                seeded = true;

                return seed is Expr.RecordConstruction { Wildcard: null } fresh
                    && fresh.Definition.Name == record && fresh.Definition.Fields.Count + 1 == width
                    && (accepts is null || accepts(fresh)) && (acceptsEntry is null || acceptsEntry(caller, call));
            }
            );

            return valid && seeded;
        }

        private static bool IsFoldField(
            Expr.RecordAccess access,
            string input,
            string name,
            int width
        ) =>
            access.Name == name && access.Arity == width && access.Value is Expr.Variable variable && variable.Name == input;

        private static (Expr.RecordAccess Access, Atom Empty)? ReadFoldGuard(Expr? guard) =>
            guard is Expr.Binary
            {
                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                Left: Expr.RecordAccess access,
                Right: Expr.Literal { Value: Atom empty }
            } ? (access, empty) : null;

        private sealed record FoldDuplicate(
            Expr.Case Choice,
            SortedDictionary<Atom, int> Fields,
            Term Tag,
            Expr.Call Exit
        );

        private FoldDuplicate? ReadFoldDuplicate(
            Clause row,
            string record,
            int width,
            bool pair
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    { Items: [var item], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable state, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable previous,
                            Value: Expr.Case { Value: Expr.Variable selector } choice
                        },
                        Expr.Call
                        {
                            Function: AutoImportNames.Exit, Arguments: [
                            Expr.Tuple { Items: [var reason, Expr.Tuple detail] }]
                        } exit]
                    }
                }
                || !owner.ResolvesErlangBif(exit) || !TryFoldSourceConstant(reason, out var tag)
                || row.Patterns.Skip(2).Any(p => p is not Erlang.Pattern.Variable))
            {
                return null;
            }

            var parameters = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().Append(tail).Append(previous).ToList();
            if (pair && item is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable val] }
                && selector.Name == key.Name && MatchesVariables(
                    detail.Items,
                    key,
                    val,
                    previous
                ))
            {
                parameters.Add(key);
                parameters.Add(val);
            }
            else if (!pair && item is Erlang.Pattern.Variable atom && atom.Name == selector.Name
                && MatchesVariables(detail.Items, atom, previous))
            {
                parameters.Add(atom);
            }
            else
            {
                return null;
            }

            if (!DistinctBindings(parameters.ToArray()))
            {
                return null;
            }

            var fields = new SortedDictionary<Atom, int>(AtomDispatchOrder);
            foreach (var arm in choice.Clauses)
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom name }], Body: Expr.RecordAccess field }
                    || !IsFoldField(
                        field,
                        state.Name,
                        record,
                        width
                    ) || !fields.TryAdd(name, field.Index))
                {
                    return null;
                }
            }

            return new(
                choice,
                fields,
                tag,
                exit
            );
        }

        private sealed record FoldEntryRow(
            Clause Clause,
            Erlang.Pattern.Variable State,
            Erlang.Pattern.Variable Tail,
            Erlang.Pattern.Variable? Value,
            Erlang.Pattern.Variable? Extra
        )
        {
            internal bool Distinct(params Erlang.Pattern.Variable[] others) =>
                DistinctBindings(new[] { State, Tail, Value, Extra }.OfType<Erlang.Pattern.Variable>().Concat(others).ToArray());
        }

        private bool TryEmitExclusiveRecordFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity is not (2 or 3) || function.Clauses.Count < 5
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable initial, ..],
                    Body: Expr.Variable done
                }
                || !IsEmptyListPattern(nil) || IsWildcard(initial) || initial.Name != done.Name
                || function.Clauses.SelectMany(row => LocalFunctionEntries.Walk(row.Body))
                    .OfType<Expr.RecordUpdate>().FirstOrDefault() is not { Name: var record, Arity: var width })
            {
                return false;
            }

            Expr.Call? missing = null;
            Term? absent = null;
            bool extra = function.Arity == 3;
            if (extra)
            {
                if (!IsEmptyListPattern(function.Clauses[0].Patterns[2])
                    || function.Clauses[1] is not
                    {
                        Guard: null, Patterns: [var empty, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable pending],
                        Body: Expr.Call
                        {
                            Function: AutoImportNames.Exit, Arguments: [
                            Expr.Tuple { Items: [var reason, Expr.Variable actual] }]
                        } exit
                    }
                    || !DistinctBindings(unused, pending) || !IsEmptyListPattern(empty) || actual.Name != pending.Name
                    || !owner.ResolvesErlangBif(exit) || !TryFoldSourceConstant(reason, out absent))
                {
                    return false;
                }

                missing = exit;
            }

            var clauses = function.Clauses;
            bool scalar = clauses[^1].Patterns[0] is Erlang.Pattern.List { Items: [Erlang.Pattern.Variable] };
            var reject = ReadFoldDuplicate(
                clauses[^(scalar ? 2 : 1)],
                record,
                width,
                true
            );
            var atomReject = scalar ? ReadFoldDuplicate(
                clauses[^1],
                record,
                width,
                false
            ) : null;
            if (reject is null || reject.Fields.Count < 2 || scalar && atomReject is not { Fields.Count: 1 })
            {
                return false;
            }

            var groups = new SortedDictionary<Atom, List<FoldEntryRow>>(AtomDispatchOrder);
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            (Atom Key, int Field, Atom Empty, Atom Value, Expr.Call Next)? flag = null;
            foreach (var row in clauses.Skip(extra ? 2 : 1).SkipLast(scalar ? 2 : 1))
            {
                if (row.Patterns is not [Erlang.Pattern.List
                    {
                        Items: [var item], Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable state, ..]
                    || extra && row.Patterns[2] is not Erlang.Pattern.Variable)
                {
                    return false;
                }

                var carry = extra ? (Erlang.Pattern.Variable)row.Patterns[2] : null;
                if (item is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value] })
                {
                    var entry = new FoldEntryRow(
                        row,
                        state,
                        tail,
                        value,
                        carry
                    );
                    if (!entry.Distinct())
                    {
                        return false;
                    }

                    if (!groups.TryGetValue(key, out var rows))
                    {
                        rows = [];
                        groups.Add(key, rows);
                    }

                    rows.Add(entry);
                }
                else if (scalar && flag is null && item is Erlang.Pattern.Literal { Value: Atom token }
                    && ReadFoldGuard(row.Guard) is { } guard && IsFoldField(
                        guard.Access,
                        state.Name,
                        record,
                        width
                    )
                    && atomReject!.Fields.TryGetValue(token, out int index) && index == guard.Access.Index
                    && row.Body is Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated, Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable current, Fields: [{ Value: Expr.Literal { Value: Atom replacement } } field]
                            } update
                        }, Expr.Call next]
                    }
                    && new FoldEntryRow(
                        row,
                        state,
                        tail,
                        null,
                        carry
                    ).Distinct(updated)
                    && current.Name == state.Name && update.Name == record && update.Arity == width && field.Index == index
                    && IsEdge(
                        next,
                        tail,
                        updated,
                        carry
                    ))
                {
                    flag = (token, index, guard.Empty, replacement, next);
                }
                else
                {
                    return false;
                }
            }

            if (groups.Count < 2 || scalar != flag.HasValue)
            {
                return false;
            }

            int valueRegister = function.Arity;
            int tagRegister = scalar ? valueRegister + 1 : 0;
            int tailRegister = scalar ? 0 : valueRegister + 1;
            int scratch = valueRegister + 2;
            int live = scalar ? valueRegister + 1 : scratch;
            var writers = new HashSet<int>();
            var actions = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            Func<Expr.RecordConstruction, bool>? nestedSeed = null;
            foreach (var (key, rows) in groups)
            {
                if (ReadGroup(rows) is not { } emit)
                {
                    return false;
                }

                actions.Add(key, emit);
            }

            if (flag is { } scalarField && !writers.Add(scalarField.Field))
            {
                return false;
            }

            if (!HasFreshFoldEntries(
                function,
                1,
                record,
                width,
                edges,
                seed =>
                (nestedSeed is null || nestedSeed(seed))
                && (flag is not { } scalarSlot || TryFoldSourceConstant(RecordExpressions.Create(seed).Items[scalarSlot.Field],
                    out var value) && value is Atom)
            ))
            {
                return false;
            }

            int emptyList = Label();
            int scalarTest = scalar ? Label() : failure;
            int otherScalar = scalar ? Label() : failure;
            int duplicate = Label();
            int invalid = Label();
            var labels = actions.Keys.Reverse().ToDictionary(k => k, _ => Label());
            owner.EmitNonemptyList(0, emptyList);
            owner.EmitListParts(
                0,
                XRegisterTag,
                valueRegister,
                XRegisterTag,
                tailRegister
            );
            owner.Op(IsTuple, LabelTag, scalarTest);
            owner.Operand(XRegisterTag, valueRegister);
            owner.Op(TestArity, LabelTag, otherScalar);
            owner.Operand(XRegisterTag, valueRegister);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(valueRegister, 0, tagRegister);
            owner.EmitTuplePart(valueRegister, 1, valueRegister);
            owner.EmitMembershipSelect(tagRegister, duplicate, actions.Keys.Select(k => ((Term)k, labels[k])));
            foreach (var (key, emit) in actions.Reverse())
            {
                Mark(labels[key]);
                emit(duplicate);
            }

            Mark(duplicate);
            var errors = reject.Fields.Keys.Reverse().ToDictionary(k => k, _ => Label());
            int joined = Label();
            owner.EmitMembershipSelect(tagRegister, invalid, reject.Fields.Keys.Select(k => ((Term)k, errors[k])));
            int previous = scalar ? 0 : 1;
            foreach (var (key, index) in reject.Fields.Reverse())
            {
                Mark(errors[key]);
                owner.EmitTuplePart(1, index, previous);
                if (!key.Equals(reject.Fields.Keys.First()))
                {
                    JumpTo(joined);
                }
            }

            Mark(joined);
            EmitOwnedRecordHeap(7, Math.Max(tagRegister, valueRegister) + 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, tagRegister);
            owner.Operand(XRegisterTag, valueRegister);
            owner.Operand(XRegisterTag, previous);
            Exit(reject);
            int invalidScalar = 0;
            if (flag is { } simple)
            {
                invalidScalar = Label();
                Mark(scalarTest);
                owner.EmitAtomTest(valueRegister, simple.Key.Name, invalidScalar);
                owner.EmitTuplePart(1, simple.Field, tagRegister);
                owner.EmitAtomTest(
                    tagRegister,
                    simple.Empty.Name,
                    otherScalar,
                    AtomTypeBits
                );
                EmitOwnedRecordHeap(width + 1, function.Arity);
                EmitFoldRecordSet(
                    width,
                    1,
                    1,
                    simple.Field,
                    () => owner.LiteralOperand(simple.Value)
                );
                EmitPreparedTail(simple.Next, location);
                Mark(otherScalar);
                owner.EmitAtomTest(
                    valueRegister,
                    simple.Key.Name,
                    invalidScalar,
                    AtomTypeBits | TupleTypeBits
                );
                EmitOwnedRecordHeap(6, 2);
                owner.EmitTuplePart(1, simple.Field, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(simple.Key);
                owner.Operand(XRegisterTag, 0);
                Exit(atomReject!);
            }

            Mark(emptyList);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            int missingLabel = extra ? Label() : 0;
            if (extra)
            {
                owner.EmitNilTest(XRegisterTag, 2, missingLabel);
            }

            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            if (missing is not null)
            {
                Mark(missingLabel);
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(absent!);
                owner.Operand(XRegisterTag, 2);
                EmitPreparedTail(missing with
                {
                    Module = ErlangModuleNames.Module
                }, location);
            }

            EmitBinaryCaseFailure(reject.Choice, invalid, tagRegister);
            if (scalar)
            {
                EmitBinaryCaseFailure(atomReject!.Choice, invalidScalar, valueRegister);
            }

            return true;

            void Exit(FoldDuplicate reason)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason.Tag);
                owner.Operand(XRegisterTag, 0);
                EmitPreparedTail(reason.Exit with
                {
                    Module = ErlangModuleNames.Module
                }, location);
            }

            bool IsEdge(
                Expr.Call call,
                Erlang.Pattern.Variable rest,
                Erlang.Pattern.Variable updated,
                Erlang.Pattern.Variable? carry
            ) =>
                call.Function == function.Name && call.Arguments.Count == function.Arity && HasOrdinaryClosedTryTarget(call)
                && (carry is null ? MatchesVariables(call.Arguments, rest, updated)
                    : MatchesVariables(
                        call.Arguments,
                        rest,
                        updated,
                        carry
                    ))
                && edges.Add(call);

            void Continue(Expr.Call next)
            {
                if (!scalar)
                {
                    owner.MoveToX0(XRegisterTag, tailRegister);
                }

                EmitPreparedTail(next, location);
            }

            Action<int>? ReadGroup(List<FoldEntryRow> group)
            {
                var row = group[0];
                if (group.Count == 1 && row.Clause.Guard is null && row.Clause.Body is Expr.Call pass
                    && IsEdge(
                        pass,
                        row.Tail,
                        row.State,
                        row.Extra
                    ))
                {
                    return _ => Continue(pass);
                }

                if (group.Count > 2)
                {
                    if (nestedSeed is not null)
                    {
                        return null;
                    }

                    return ReadNestedFoldGroup(
                        function,
                        group,
                        record,
                        width,
                        edges,
                        writers,
                        scalar,
                        out nestedSeed
                    );
                }

                Expr? condition = row.Clause.Guard;
                Expr? second = null;
                if (condition is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    condition = both.Left;
                    second = both.Right;
                }

                if (ReadFoldGuard(condition) is not { } guard || !IsFoldField(
                    guard.Access,
                    row.State.Name,
                    record,
                    width
                )
                    || row.Clause.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output, Value: Expr.RecordUpdate
                            { Value: Expr.Variable original, Fields: [{ Value: Expr.Variable item } set] } update
                        },
                        .., Expr.Call recurse]
                    } body
                    || body.Items.Count > 3 || !row.Distinct(output) || original.Name != row.State.Name
                    || update.Name != record || update.Arity != width || set.Index != guard.Access.Index
                    || item.Name != row.Value!.Name || !writers.Add(set.Index))
                {
                    return null;
                }

                Expr.Call? transform = null;
                Term? replacement = null;
                var newExtra = row.Extra;
                if (body.Items.Count == 3)
                {
                    if (row.Extra is null || body.Items[1] is not Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call
                            { Arguments: [var key, Expr.Variable old] } operation
                        }
                        || !row.Distinct(output, changed) || old.Name != row.Extra.Name
                        || !TryFoldSourceConstant(key, out replacement) || !BindActionCall(ref operation)
                        || operation.Module is null && !HasOrdinaryClosedTryTarget(operation))
                    {
                        return null;
                    }

                    transform = operation;
                    newExtra = changed;
                }

                if (!IsEdge(
                    recurse,
                    row.Tail,
                    output,
                    newExtra
                ))
                {
                    return null;
                }

                Expr.Call? conflict = null;
                Atom? other = null;
                Term? message = null;
                int index = 0;
                if (group.Count == 2)
                {
                    var alt = group[1];
                    if (ReadFoldGuard(second) is not { } blocked || !IsFoldField(
                        blocked.Access,
                        row.State.Name,
                        record,
                        width
                    )
                        || ReadFoldGuard(alt.Clause.Guard) is not { } repeated
                        || !IsFoldField(
                            repeated.Access,
                            alt.State.Name,
                            record,
                            width
                        )
                        || repeated.Access.Index != set.Index || !repeated.Empty.Equals(guard.Empty)
                        || alt.Clause.Body is not Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable present, Value: Expr.RecordAccess read },
                            Expr.Call
                            {
                                Function: AutoImportNames.Exit, Arguments: [
                                Expr.Tuple { Items: [var why, Expr.Variable attempted, Expr.Variable held] }]
                            } exit]
                        }
                        || !IsFoldField(
                            read,
                            alt.State.Name,
                            record,
                            width
                        ) || !alt.Distinct(present)
                        || read.Index != blocked.Access.Index || held.Name != present.Name || attempted.Name != alt.Value!.Name
                        || !owner.ResolvesErlangBif(exit) || !TryFoldSourceConstant(why, out message))
                    {
                        return null;
                    }

                    conflict = exit;
                    index = blocked.Access.Index;
                    other = blocked.Empty;
                }
                else if (second is not null)
                {
                    return null;
                }

                return fallback =>
                {
                    owner.EmitTuplePart(1, set.Index, scratch);
                    owner.EmitAtomTest(scratch, guard.Empty.Name, fallback);
                    int blocked = conflict is null ? 0 : Label();
                    if (conflict is not null)
                    {
                        owner.EmitTuplePart(1, index, tagRegister);
                        owner.EmitAtomTest(tagRegister, other!.Name, blocked);
                    }

                    if (transform is not null)
                    {
                        EmitFrameAllocation(live, 2, width + 1);
                        EmitFrameInitialization(0, 1);
                        SaveOutgoingX(tailRegister, 1);
                        EmitFoldRecordSet(
                            width,
                            1,
                            0,
                            set.Index,
                            () => owner.Operand(XRegisterTag, valueRegister),
                            outputTag: YRegisterTag
                        );
                        owner.MoveRegister(
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            1
                        );
                        owner.EmitConstant(replacement!, 0);
                        var at = EmitBranchCall(transform, location);
                        ReloadOutgoingY(0, 1);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            2
                        );
                        ReloadOutgoingY(1, 0);
                        EmitProtectedProjectionTail(recurse, 2, at);
                    }
                    else
                    {
                        EmitOwnedRecordHeap(width + 1, live);
                        EmitFoldRecordSet(
                            width,
                            1,
                            1,
                            set.Index,
                            () => owner.Operand(XRegisterTag, valueRegister)
                        );
                        Continue(recurse);
                    }

                    if (conflict is not null)
                    {
                        Mark(blocked);
                        EmitOwnedRecordHeap(4, Math.Max(tagRegister, valueRegister) + 1);
                        owner.EmitTupleHeader(XRegisterTag, 3);
                        owner.LiteralOperand(message!);
                        owner.Operand(XRegisterTag, valueRegister);
                        owner.Operand(XRegisterTag, tagRegister);
                        EmitPreparedTail(conflict with
                        {
                            Module = ErlangModuleNames.Module
                        }, location);
                    }
                };
            }
        }
    }
}
