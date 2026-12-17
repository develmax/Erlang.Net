using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetainedEventRow(
            Atom Tag,
            int Width,
            Atom Value,
            int Selector,
            int? Outer,
            int? Inner,
            Action<int?> Emit
        );

        // Share the projection of an outer value only where it is used by
        // distinct variants with the same event width. The nested selector
        // may overwrite the event register after its last field read.
        private bool TryEmitRetainedEventRows(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [_, _, .., { Guard: null, Patterns: [var shape, var state] } last]
                || ReadEventRecord(shape) is not { Alias: { } envelope, Fields.Count: 0 } outer
                || function.Clauses[0].Patterns[0] is not Erlang.Pattern.Tuple head)
                return false;

            int column = Array.FindIndex(head.Items.ToArray(), item => item is Erlang.Pattern.Tuple);
            var required = ReadEventRecord(state);
            if (column <= 0 || required is not null && required is not { Alias: not null, Fields.Count: 0 })
                return false;

            var rows = new List<RetainedEventRow>();
            var cold = new List<(int Label, Action Emit)>();
            var unique = new HashSet<(Atom Tag, int Width, Atom Key)>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Tuple input, _] }
                    || !HasTupleTag(input, out var atom) || !atom.Equals(outer.Tag) || input.Items.Count != outer.Count
                    || input.Items[column] is not Erlang.Pattern.Tuple data || !HasTupleTag(data, out var tag))
                    return false;

                int selector = FindAtomSelectorColumn([data], data.Items.Count);
                if (selector < 0 || data.Items[selector] is not Erlang.Pattern.Literal { Value: Atom key }
                    || !unique.Add((tag, data.Items.Count, key))
                    || !ReadField(input, column, out var field) || !ReadField(data, selector, out var argument)
                    || ReadArm(
                        clause,
                        null,
                        field,
                        argument
                    ) is not { } emit)
                    return false;

                rows.Add(new(
                    tag,
                    data.Items.Count,
                    key,
                    selector,
                    field?.Index,
                    argument?.Index,
                    emit
                ));
            }

            if (ReadArm(
                last,
                envelope,
                null,
                null
            ) is not { } fallback
                || !rows.Any(row => row.Outer.HasValue) || rows.All(row => row.Inner is null) && required is null)
                return false;

            var widths = rows.GroupBy(row => row.Width).OrderBy(group => group.Key).ToArray();
            if (widths.Any(group => group.Select(row => row.Selector).Distinct().Count() != 1
                || group.Select(row => row.Outer).OfType<int>().Distinct().Count() > 1))
                return false;

            EmitDetailRecordTest(
                0,
                outer.Count,
                outer.Tag,
                failure
            );
            owner.EmitTuplePart(0, column, 2);
            int miss = Label();
            int[] labels = widths.Length > 1 ? widths.Select(_ => Label()).Reverse().ToArray() : [];
            if (widths.Length > 1)
                owner.EmitTupleArityDispatch(miss, widths.Select((group, i) => (group.Key, labels[i])).ToArray(), 2);
            else if (rows.All(row => row.Tag.Equals(rows[0].Tag)))
                EmitDetailRecordTest(
                    2,
                    rows[0].Width,
                    rows[0].Tag,
                    miss
                );
            else
                EmitTupleArityGuard(2, rows[0].Width, miss);

            for (int i = widths.Length - 1; i >= 0; i--)
            {
                var group = widths[i];
                if (widths.Length > 1)
                    Mark(labels[i]);

                int? shared = null;
                if (group.Count(row => row.Outer.HasValue) > 1)
                {
                    shared = 3;
                    owner.EmitTuplePart(0, group.First(row => row.Outer.HasValue).Outer!.Value, shared.Value);
                }

                int scratch = shared is null ? 3 : 4;
                var tags = group.GroupBy(row => row.Tag).OrderBy(row => row.Key, MapKeyOrder).ToArray();
                int selected = tags.Length > 1 ? scratch + 1
                    : group.All(row => row.Inner is null) ? 2 : scratch;
                if (tags.Length > 1 || widths.Length > 1)
                    owner.EmitTuplePart(2, 0, scratch);
                if (tags.Length == 1 && widths.Length > 1)
                    owner.EmitAtomTest(scratch, tags[0].Key.Name, miss);

                owner.EmitTuplePart(2, group.First().Selector, selected);
                Dispatch(
                    tags,
                    value => value.Key,
                    scratch,
                    tags.Length > 1,
                    kind =>
                {
                    var alternatives = kind.OrderBy(row => row.Value, MapKeyOrder).ToArray();
                    Dispatch(
                        alternatives,
                        row => row.Value,
                        selected,
                        true,
                        row => row.Emit(shared)
                    );
                }
                );
            }

            Mark(miss);
            fallback(null);
            foreach (var branch in cold)
            {
                Mark(branch.Label);
                branch.Emit();
            }

            return true;

            void Dispatch<T>(
                T[] items,
                Func<T, Atom> key,
                int register,
                bool test,
                Action<T> emit
            )
            {
                if (items.Length == 1)
                {
                    if (test)
                        owner.EmitAtomTest(register, key(items[0]).Name, miss);

                    emit(items[0]);

                    return;
                }

                var targets = items.Select(_ => Label()).Reverse().ToArray();
                EmitAtomMatrixSelection(register, miss, items.Select((item, index) => (key(item), targets[index])));
                for (int j = items.Length - 1; j >= 0; j--)
                {
                    Mark(targets[j]);
                    emit(items[j]);
                }
            }

            static bool ReadField(Erlang.Pattern.Tuple pattern, int skip, out (string Name, int Index)? field)
            {
                field = null;
                for (int i = 1; i < pattern.Items.Count; i++)
                {
                    if (i == skip || IsSharedEntryWildcard(pattern.Items[i]))
                        continue;
                    if (field is not null || pattern.Items[i] is not Erlang.Pattern.Variable binding)
                        return false;

                    field = (binding.Name, i);
                }

                return true;
            }

            Action<int?>? ReadArm(
                Clause clause,
                Erlang.Pattern.Variable? alias,
                (string Name, int Index)? field,
                (string Name, int Index)? argument
            )
            {
                var names = clause.Patterns.SelectMany(Semantics.Variables).ToArray();
                var bound = names.ToHashSet(StringComparer.Ordinal);
                var record = ReadEventRecord(clause.Patterns[1]);
                var input = record?.Alias ?? clause.Patterns[1] as Erlang.Pattern.Variable;
                if (input is null || IsWildcard(input) || names.Length != bound.Count
                    || (record is null) != (required is null) || record is not null && (!record.Tag.Equals(required!.Tag) || record.Count != required!.Count)
                    || clause.Body is not Expr.Sequence
                    {
                        Items: [_, .., Expr.Tuple
                        {
                            Items: [
                        Expr.Literal reply, Expr.Variable result]
                        }]
                    } body || result.Name != input.Name)
                    return null;

                var items = body.Items.SkipLast(1).ToArray();
                Action<int?>? effect;
                if (items is [Expr.Case selection] && selection.Value is Expr.Variable tested && argument is { } member && tested.Name == member.Name)
                    effect = Choice(selection, member.Index);
                else if (items is [.., Expr.Call call] && TryResolveOrdinaryCallTarget(call, out _))
                    effect = ReadCall(call);
                else
                    return null;

                if (effect is null)
                    return null;

                return register =>
                {
                    if (record is not null)
                        EmitDetailRecordTest(
                            1,
                            record.Count,
                            record.Tag,
                            failure
                        );

                    effect(register);
                    EmitRetainedRecordReply([reply.Value]);
                };

                bool StateProjection(Expr.RecordAccess access) =>
                    access.Value is Expr.Variable source && source.Name == input.Name && access.Index > 0 && access.Index < access.Arity
                    && (record is null || record.Count == access.Arity && record.Tag.Name == access.Name);

                void Check(Expr.RecordAccess access)
                {
                    if (record is not null)
                        return;

                    int bad = Label();
                    EmitDetailRecordTest(
                        1,
                        access.Arity,
                        Term.A(access.Name),
                        bad
                    );
                    cold.Add((bad, () =>
                    {
                        owner.EmitLine(new(access.PreprocessorFile ?? location.File, access.SourceLine));
                        owner.Op(BadRecord, XRegisterTag, 1);
                    }
                    ));
                }

                Action<int?>? Choice(Expr.Case selection, int index)
                {
                    var alternatives = new SortedDictionary<long, (Expr.RecordAccess Read, Expr.Call Call, Term Message)>();
                    long? ignored = null;
                    foreach (var branch in selection.Clauses)
                    {
                        if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer number }] }
                            || number.Value < long.MinValue || number.Value > long.MaxValue)
                            return null;

                        long id = (long)number.Value;
                        if (branch.Body is Expr.Literal && ignored is null)
                            ignored = id;
                        else if (branch.Body is not Expr.Call { Arguments: [Expr.RecordAccess read, var text, var empty] } step
                            || !StateProjection(read) || !TryResolveOrdinaryCallTarget(step, out _)
                            || !TryFoldSourceConstant(text, out var message) || !IsNilExpression(empty)
                            || !alternatives.TryAdd(id, (read, step, message)))
                            return null;
                    }

                    if (ignored is not long skip || alternatives.ContainsKey(skip) || alternatives.Count < 2)
                        return null;

                    return _ =>
                    {
                        EmitFrameAllocation(3, 1);
                        SaveOutgoingX(1, 0);
                        owner.EmitTuplePart(2, index, 0);
                        int invalid = Label();
                        var targets = alternatives.Reverse().Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
                        int join = Label();
                        EmitLiteralBranches(0, invalid, targets.Select(item => ((Term)Term.I(item.Key), item.Label))
                            .Append(((Term)Term.I(skip), join)).ToArray());
                        foreach (var target in targets)
                        {
                            Mark(target.Label);
                            Check(target.Value.Read);
                            EmitEmpty(target.Value.Read, target.Value.Message, target.Value.Call);
                            if (target.Label != targets[^1].Label)
                                JumpTo(join);
                        }
                        Mark(join);
                        cold.Add((invalid, () => EmitCaseEnd(CaseSourceLocation(selection))));
                    };
                }

                void EmitEmpty(Expr.RecordAccess read, Term text, Expr.Call call)
                {
                    owner.EmitTuplePart(1, read.Index, 0);
                    owner.EmitConstant(Nil.Value, 2);
                    owner.EmitConstant(text, 1);
                    EmitBranchCall(call, location);
                }

                Action<int?>? ReadCall(Expr.Call call)
                {
                    if (items.Length == 1 && alias is not null && call.Arguments is [var template, Expr.List
                        {
                            Tail: null, Items: [Expr.Variable sent]
                        }] && sent.Name == alias.Name
                        && TryFoldSourceConstant(template, out var direct))
                    {
                        return _ =>
                        {
                            EmitFrameAllocation(2, 1, ConsHeapWords);
                            SaveOutgoingX(1, 0);
                            EmitWindowSingleton(XRegisterTag, 0, 1);
                            owner.EmitConstant(direct, 0);
                            EmitBranchCall(call, location);
                        };
                    }

                    if (call.Arguments is not [Expr.RecordAccess read, var text, var payload] || !StateProjection(read)
                        || !TryFoldSourceConstant(text, out var message))
                        return field is { } subject ? ReadRetainedEventInsert(items, subject, bound) : null;

                    if (items.Length == 1 && IsNilExpression(payload))
                        return _ =>
                        {
                            Check(read);
                            EmitFrameAllocation(2, 1);
                            SaveOutgoingX(1, 0);
                            EmitEmpty(read, message, call);
                        };

                    if (payload is not Expr.List { Tail: null, Items: [var item] })
                        return null;

                    if (items.Length == 1 && item is Expr.Variable whole && whole.Name == alias?.Name)
                        return _ =>
                        {
                            Check(read);
                            EmitFrameAllocation(2, 1, ConsHeapWords);
                            SaveOutgoingX(1, 0);
                            EmitWindowSingleton(XRegisterTag, 0, 2);
                            owner.EmitTuplePart(1, read.Index, 0);
                            owner.EmitConstant(message, 1);
                            EmitBranchCall(call, location);
                        };

                    if (field is not { } columnValue)
                        return null;

                    if (items.Length == 1 && argument is { } sub && item is Expr.Call
                        {
                            Arguments: [
                            Expr.Variable first, Expr.Variable second]
                        } nested && first.Name == columnValue.Name
                        && second.Name == sub.Name && TryResolveOrdinaryCallTarget(nested, out _))
                        return register =>
                        {
                            Check(read);
                            EmitFrameAllocation((register ?? 2) + 1, 1);
                            SaveOutgoingX(1, 0);
                            owner.EmitTuplePart(2, sub.Index, 1);
                            if (register is int held)
                                owner.MoveToX0(XRegisterTag, held);
                            else
                                owner.EmitTuplePart(0, columnValue.Index, 0);

                            Finish(EmitBranchCall(nested, location));
                        };

                    if (record is null || item is not Expr.Variable computed || items is not [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable firstValue, Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable source, Expr.List
                                {
                                    Tail: null, Items: [Expr.Tuple
                                    {
                                        Items: [Expr.Literal label, Expr.Variable detail]
                                    }]
                                }]
                            } open
                        }, .., _]
                        || source.Name != columnValue.Name || !record.Fields.TryGetValue(detail.Name, out int position)
                        || !TryResolveOrdinaryCallTarget(open, out _) || !BindOnce(bound, firstValue))
                        return null;

                    var calls = new List<(Expr.Call Call, List<(int, Term)> Constants)>();
                    string current = firstValue.Name;
                    foreach (var expression in items.Skip(1).SkipLast(1))
                    {
                        if (expression is not Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable next,
                                Value: Expr.Call { Arguments: [Expr.Variable supplied, ..] } transform
                            }
                            || current != supplied.Name || !BindOnce(bound, next) || !TryResolveOrdinaryCallTarget(transform, out _))
                            return null;

                        var constants = new List<(int, Term)>();
                        for (int index = 1; index < transform.Arguments.Count; index++)
                        {
                            if (!TryFoldSourceConstant(transform.Arguments[index], out var literal))
                                return null;

                            constants.Add((index, literal));
                        }

                        current = next.Name;
                        calls.Add((transform, constants));
                    }

                    if (computed.Name != current)
                        return null;

                    return _ =>
                    {
                        EmitFrameAllocation(2, 1, 3 + ConsHeapWords);
                        SaveOutgoingX(1, 0);
                        owner.EmitTuplePart(1, position, 1);
                        owner.EmitTupleHeader(XRegisterTag, 2, 1);
                        owner.LiteralOperand(label.Value);
                        owner.Operand(XRegisterTag, 1);
                        EmitWindowSingleton(XRegisterTag, 1, 1);
                        owner.EmitTuplePart(0, columnValue.Index, 0);
                        var at = EmitBranchCall(open, location);
                        foreach (var step in calls)
                        {
                            owner.EmitOrderedTailMoves([], step.Constants);
                            at = EmitBranchCall(step.Call, at);
                        }

                        Finish(at);
                    };

                    void Finish(BeamSourceLocation previous)
                    {
                        EmitOwnedRecordHeap(ConsHeapWords, 1);
                        EmitWindowSingleton(XRegisterTag, 0, 2);
                        EmitSavedRecordField(0, read.Index, 0);
                        owner.EmitConstant(message, 1);
                        EmitBranchCall(call, previous);
                    }
                }
            }
        }

        private Action<int?>? ReadRetainedEventInsert(Expr[] effects, (string Name, int Index) field, HashSet<string> names)
        {
            if (effects is not [Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable created, Value: Expr.Call
                    {
                        Arguments: [Expr.Variable target, ..]
                    } make
                }, Expr.Call { Arguments: [Expr.Variable child, ..] } update,
                    Expr.Call { Arguments: [Expr.Variable parent, ..] } submit]
                || field.Name != target.Name || field.Name != parent.Name || !BindOnce(names, created) || child.Name != created.Name
                || !TryResolveOrdinaryCallTarget(make, out _) || !TryResolveOrdinaryCallTarget(update, out _)
                || !TryResolveOrdinaryCallTarget(submit, out _))
                return null;

            var constants = new Dictionary<Expr.Call, List<(int, Term)>>(ReferenceEqualityComparer.Instance);
            var saved = new List<(int, int)> { (0, 1) };
            foreach (var call in new[] { make, update, submit })
            {
                var args = new List<(int, Term)>();
                for (int i = 1; i < call.Arguments.Count; i++)
                {
                    if (ReferenceEquals(call, submit) && call.Arguments[i] is Expr.Variable input && input.Name == created.Name)
                        saved.Add((i, 0));
                    else if (TryFoldSourceConstant(call.Arguments[i], out var literal))
                        args.Add((i, literal));
                    else
                        return null;
                }

                constants.Add(call, args);
            }

            if (saved.Count == 1)
                return null;

            return register =>
            {
                if (register is null)
                    owner.EmitTuplePart(0, field.Index, 2);

                int value = register ?? 2;
                EmitFrameAllocation(value + 1, 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(value, 1);
                SaveOutgoingX(1, 2);
                owner.EmitOrderedTailMoves([(0, value)], constants[make]);
                var at = EmitBranchCall(make, location);
                SaveOutgoingX(0, 0);
                owner.EmitOrderedTailMoves([], constants[update]);
                at = EmitBranchCall(update, at);
                owner.EmitOrderedTailMoves([], constants[submit], saved);
                EmitRangeTrim(2, 1);
                EmitBranchCall(submit, at);
            };
        }
    }
}
