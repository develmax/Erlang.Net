using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // One seed can be consumed at several call sites when they are
        // mutually exclusive case alternatives. Require every use of the
        // binding to be a direct argument of an invocation in its own arm.
        private static Expr? ReadCaseTransferredFoldInput(FunctionDefinition caller, Expr.Call call, int column)
        {
            if (ReadTransferredFoldInput(caller, call, column) is { } simple)
            {
                return simple;
            }

            if (call.Arguments[column] is not Expr.Variable v
                || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not
                { Body: Expr.Sequence { Items: [.., Expr.Case choice] } body } clause
                || clause.Patterns.SelectMany(Semantics.Variables).Contains(v.Name)
                || body.Items.SkipLast(1).OfType<Expr.Match>().Where(item => item.Pattern is Erlang.Pattern.Variable variable
                    && variable.Name == v.Name).ToArray() is not [var seed])
            {
                return null;
            }

            var nodes = LocalFunctionEntries.Walk(body).ToArray();
            if (nodes.OfType<Expr.Variable>().Count(item => item.Name == v.Name) != choice.Clauses.Count
                || nodes.OfType<Expr.Match>().Count(item => Semantics.Variables(item.Pattern).Contains(v.Name)) != 1
                || nodes.Any(node => node is Expr.Fun or Expr.Try or Expr.Receive or Expr.ListComprehension
                    or Expr.BinaryComprehension or Expr.MapComprehension || node is Expr.Case nested && !ReferenceEquals(nested, choice))
                || choice.Clauses.Any(arm => arm.Patterns.SelectMany(Semantics.Variables).Contains(v.Name)
                    || LocalFunctionEntries.Walk(arm.Body).OfType<Expr.Call>().Count(item =>
                        item is { Module: null, DynamicRemote: false } && item.Function == call.Function
                        && item.Arguments.Count == call.Arguments.Count
                        && item.Arguments[column] is Expr.Variable input && input.Name == v.Name) != 1))
            {
                return null;
            }

            return seed.Value;
        }

        private sealed record LinearFoldPlan(
            IReadOnlyDictionary<Expr.Call, (string Record, int Width)> Consumed,
            Action<int> Emit
        );

        private bool IsFreshFoldExit(
            FunctionDefinition caller,
            Expr.Call site,
            string tag,
            int width,
            int field,
            Term initial
        ) =>
            ReadLinearFold(
                caller,
                site,
                field,
                initial
            ) is { } plan
            && plan.Consumed.TryGetValue(site, out var type) && type == (tag, width);

        private bool TryEmitLinearFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || ReadLinearFold(function) is not { } plan)
            {
                return false;
            }

            plan.Emit(failure);

            return true;
        }

        private LinearFoldPlan? ReadLinearFold(
            FunctionDefinition function,
            Expr.Call? exit = null,
            int preservedField = -1,
            Term? initial = null
        )
        {
            int count = function.Arity;
            if (count is < 3 or > 6 || function.Clauses.Count is not (2 or 3)
                || function.Clauses.Where(c => c.Body is Expr.Case).ToArray() is not [
                { Guard: null, Body: Expr.Case { Value: Expr.Variable examined } choice } step]
                || function.Clauses[0] != step && function.Clauses[1] != step)
            {
                return null;
            }

            int cursor = step.Patterns[0] is Erlang.Pattern.List ? 0 : count - 1;
            if (step.Patterns[cursor] is not Erlang.Pattern.List
                { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest }
                || head.Name != examined.Name)
            {
                return null;
            }

            var args = step.Patterns.Select((p, i) => i == cursor ? rest : p).OfType<Erlang.Pattern.Variable>().ToArray();
            if (args.Length != count || !DistinctBindings([.. args, head]))
            {
                return null;
            }

            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var updated = new Dictionary<int, (string Record, int Width, HashSet<int> Atoms)>();
            var arbitrary = new HashSet<int>();
            var nonLists = new HashSet<int>();
            int transferred = -1;
            int spine = -1;
            var arbitraryFields = new HashSet<(int Column, int Index)>();
            var consumed = new Dictionary<Expr.Call, (string, int)>(ReferenceEqualityComparer.Instance);
            var failures = new List<Action>();
            var columns = ReadColumn(
                choice,
                count,
                count + 1,
                count + 2,
                [.. args, head],
                false
            );
            if (columns is null || function.Clauses.Where(c => IsEmptyListPattern(c.Patterns[cursor])).ToArray()
                is not [{ Guard: null } last] || ReadResult(last, null) is not { } finish)
            {
                return null;
            }

            Action? single = null;
            if (function.Clauses.Count == 3)
            {
                if (function.Clauses[0] is not { Guard: Expr.Call type } first
                    || first.Patterns[cursor] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: null }
                    || !RecordTest(
                        type,
                        item,
                        out var kind,
                        out int size
                    ) || ReadResult(first, item) is not { } singleton)
                {
                    return null;
                }

                single = () =>
                {
                    int more = Label();
                    EmitDetailRecordTest(
                        count,
                        size,
                        kind,
                        more
                    );
                    owner.EmitNilTest(XRegisterTag, cursor, more);
                    singleton();
                    Mark(more);
                };
            }

            // At a consuming call, the selected field must be untouched on
            // every backedge. Its companion list starts empty and changes
            // only by prepending cells or appending to that same list.
            if (exit is not null && (transferred < 0 || spine < 0 || spine == cursor || spine >= count
                || !updated.TryGetValue(transferred, out var state)
                || preservedField <= 0 || preservedField >= state.Width || state.Atoms.Contains(preservedField)
                || arbitraryFields.Contains((transferred, preservedField)) || updated.ContainsKey(spine)
                || nonLists.Contains(spine)))
            {
                return null;
            }

            foreach (var (index, type) in updated)
            {
                bool seeded = false;
                if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity)) || arbitrary.Contains(index)
                    || type.Atoms.Any(field => arbitraryFields.Contains((index, field)))
                    || !HasOnlyLocalCalls(
                        function,
                        count,
                        (caller, call) =>
                    {
                        if (caller.Name == function.Name && caller.Arity == count)
                        {
                            return edges.Contains(call);
                        }

                        seeded = true;

                        return ReadCaseTransferredFoldInput(caller, call, index) is Expr.RecordConstruction { Wildcard: null } seed
                            && seed.Definition.Name == type.Record && seed.Definition.Fields.Count + 1 == type.Width
                            && (index != transferred
                                || TryFoldSourceConstant(RecordExpressions.Create(seed).Items[preservedField], out var original)
                                    && original.Equals(initial)
                                    && ReadCaseTransferredFoldInput(caller, call, spine) is { } input && IsNilExpression(input))
                            && type.Atoms.All(i => TryFoldSourceConstant(RecordExpressions.Create(seed).Items[i], out var value)
                                && value is Atom);
                    }
                    ) || !seeded)
                {
                    return null;
                }
            }

            return new LinearFoldPlan(
                consumed,
                failure =>
            {
                int end = Label();
                owner.EmitNonemptyList(cursor, end);
                owner.EmitListParts(
                    cursor,
                    XRegisterTag,
                    count,
                    XRegisterTag,
                    cursor
                );
                single?.Invoke();
                columns();
                Mark(end);
                owner.EmitNilTest(XRegisterTag, cursor, failure);
                finish();
                foreach (var emit in failures.AsEnumerable().Reverse())
                {
                    emit();
                }
            }
            );

            bool RecordTest(
                Expr.Call test,
                Erlang.Pattern.Variable item,
                out Atom tag,
                out int size
            )
            {
                if (test is
                    {
                        Function: AutoImportNames.IsRecord, Arguments: [
                    Expr.Variable value, Expr.Literal { Value: Atom name }, Expr.Literal { Value: Integer width }]
                    }
                    && value.Name == item.Name && owner.ResolvesErlangBif(test) && width.Value > 0 && width.Value <= int.MaxValue)
                {
                    tag = name;
                    size = (int)width.Value;

                    return true;
                }

                tag = null!;
                size = 0;

                return false;
            }

            Action? ReadColumn(
                Expr.Case decision,
                int input,
                int key,
                int payload,
                List<Erlang.Pattern.Variable> names,
                bool nested
            )
            {
                var pairs = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
                var symbols = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
                Action? testRecord = null;
                foreach (var arm in decision.Clauses)
                {
                    if (arm.Patterns is not [var pattern])
                    {
                        return null;
                    }

                    if (IsWildcard(pattern) && !nested && ReferenceEquals(decision.Clauses[0], arm)
                        && arm.Guard is Expr.Call type && RecordTest(
                            type,
                            head,
                            out var kind,
                            out int size
                        ))
                    {
                        if (ReadEdge(
                            arm with { Guard = null },
                            head,
                            input,
                            input + 1,
                            key,
                            names
                        ) is not { } consume)
                        {
                            return null;
                        }

                        testRecord = () =>
                        {
                            int next = Label();
                            EmitDetailRecordTest(
                                input,
                                size,
                                kind,
                                next
                            );
                            consume(next);
                            Mark(next);
                        };
                    }
                    else if (pattern is Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                    }
                        && DistinctBindings([.. names, value]))
                    {
                        if (!nested && arm is { Guard: null, Body: Expr.Case { Value: Expr.Variable selected } inner }
                            && selected.Name == value.Name)
                        {
                            if (ReadColumn(
                                inner,
                                payload,
                                input,
                                key,
                                [.. names, value],
                                true
                            ) is not { } nestedEmit
                                || !pairs.TryAdd(tag, _ => nestedEmit()))
                            {
                                return null;
                            }
                        }
                        else if (ReadEdge(
                            arm,
                            value,
                            payload,
                            payload + 1,
                            key,
                            [.. names, value]
                        ) is not { } emit
                            || !pairs.TryAdd(tag, emit))
                        {
                            return null;
                        }
                    }
                    else if (pattern is not Erlang.Pattern.Literal { Value: Atom atom }
                        || ReadEdge(
                            arm,
                            null,
                            input,
                            count,
                            key,
                            names
                        ) is not { } symbolEmit || !symbols.TryAdd(atom, symbolEmit))
                    {
                        return null;
                    }
                }

                if (pairs.Count < 2 || symbols.Count == 1)
                {
                    return null;
                }

                return () =>
                {
                    int miss = Label();
                    failures.Add(() => EmitBinaryCaseFailure(decision, miss, input));
                    testRecord?.Invoke();
                    int scalar = symbols.Count == 0 ? miss : Label();
                    owner.Op(IsTuple, LabelTag, scalar);
                    owner.Operand(XRegisterTag, input);
                    owner.Op(TestArity, LabelTag, miss);
                    owner.Operand(XRegisterTag, input);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.EmitTuplePart(input, 0, key);
                    owner.EmitTuplePart(input, 1, payload);
                    Select(key, pairs);
                    if (symbols.Count > 0)
                    {
                        Mark(scalar);
                        Select(input, symbols);
                    }

                    void Select(int register, SortedDictionary<Atom, Action<int>> table)
                    {
                        var labels = table.Keys.Reverse().ToDictionary(k => k, _ => Label());
                        owner.EmitMembershipSelect(register, miss, table.Keys.Select(k => ((Term)k, labels[k])));
                        foreach (var (name, emit) in table.Reverse())
                        {
                            Mark(labels[name]);
                            emit(miss);
                        }
                    }
                };
            }

            Action<int>? ReadEdge(
                Clause row,
                Erlang.Pattern.Variable? item,
                int payload,
                int live,
                int scratch,
                List<Erlang.Pattern.Variable> names
            )
            {
                IReadOnlyList<Expr> body = row.Body is Expr.Sequence sequence ? sequence.Items : [row.Body];
                if (body is not [.., Expr.Call next] || body.Count > 2 || next.Function != function.Name
                    || next.Arguments.Count != count || !HasOrdinaryClosedTryTarget(next) || !edges.Add(next)
                    || next.Arguments[cursor] is not Expr.Variable nextTail || nextTail.Name != rest.Name)
                {
                    return null;
                }

                var changed = next.Arguments.Select((arg, i) => arg is Expr.Variable same && same.Name == args[i].Name ? -1 : i)
                    .Where(i => i >= 0).ToArray();
                if (changed is not [int index])
                {
                    return null;
                }

                string original = args[index].Name;
                Expr change = next.Arguments[index];
                if (body.Count == 2)
                {
                    if (body[0] is not Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var value }
                        || change is not Expr.Variable local || bound.Name != local.Name || !DistinctBindings([.. names, bound]))
                    {
                        return null;
                    }

                    change = value;
                }

                if (ReadFoldGuard(row.Guard) is { } test && change is Expr.RecordUpdate
                    { Value: Expr.Variable before, Fields: [var field] } rewrite && before.Name == original
                    && IsFoldField(
                        test.Access,
                        original,
                        rewrite.Name,
                        rewrite.Arity
                    ) && field.Index == test.Access.Index)
                {
                    if (!updated.TryGetValue(index, out var type))
                    {
                        type = (rewrite.Name, rewrite.Arity, []);
                        updated.Add(index, type);
                    }

                    if (type.Record != rewrite.Name || type.Width != rewrite.Arity)
                    {
                        return null;
                    }

                    Action emit;
                    if (item is null && field.Value is Expr.Literal { Value: Atom constant })
                    {
                        type.Atoms.Add(field.Index);
                        emit = () => owner.LiteralOperand(constant);
                    }
                    else if (item is not null && field.Value is Expr.Variable variable && variable.Name == item.Name)
                    {
                        arbitraryFields.Add((index, field.Index));
                        emit = () => owner.Operand(XRegisterTag, payload);
                    }
                    else
                    {
                        return null;
                    }

                    return miss =>
                    {
                        owner.EmitTuplePart(index, field.Index, scratch);
                        owner.EmitAtomTest(
                            scratch,
                            test.Empty.Name,
                            miss,
                            type.Atoms.Contains(field.Index) ? AtomTypeBits : 0
                        );
                        EmitOwnedRecordHeap(type.Width + 1, live);
                        EmitFoldRecordSet(
                            type.Width,
                            index,
                            index,
                            field.Index,
                            emit
                        );
                        EmitPreparedTail(next, location);
                    };
                }

                arbitrary.Add(index);
                if (item is null)
                {
                    return null;
                }

                if (row.Guard is Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom empty }
                    }
                    && tested.Name == original && change is Expr.Variable replacement && replacement.Name == item.Name)
                {
                    nonLists.Add(index);

                    return miss =>
                    {
                        owner.EmitAtomTest(index, empty.Name, miss);
                        owner.MoveRegister(
                            XRegisterTag,
                            payload,
                            XRegisterTag,
                            index
                        );
                        EmitPreparedTail(next, location);
                    };
                }

                if (row.Guard is not null)
                {
                    return null;
                }

                if (change is Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable previous }
                    && first.Name == item.Name && previous.Name == original)
                {
                    return _ =>
                    {
                        EmitOwnedRecordHeap(ConsHeapWords, live);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, payload), index, index);
                        EmitPreparedTail(next, location);
                    };
                }

                bool append = change is Expr.Binary;
                Expr.Call invoke;
                if (change is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable segment, Right: Expr.Variable old } op
                    && segment.Name == item.Name && old.Name == original)
                {
                    invoke = FoldAppendCall(op) with
                    {
                        PreprocessorFile = op.PreprocessorFile,
                        SourceLine = op.PreprocessorLine > 0 ? op.PreprocessorLine : op.SourceLine
                    };
                }
                else if (change is Expr.Call call && MatchesVariables(call.Arguments, args[index], item)
                    && HasOrdinaryClosedTryTarget(call))
                {
                    nonLists.Add(index);
                    invoke = call;
                }
                else
                {
                    return null;
                }

                if (index <= 1 || payload <= 1)
                {
                    return null;
                }

                return _ =>
                {
                    var saved = Enumerable.Range(0, count).Where(i => i != cursor && i != index).Reverse().Prepend(cursor).ToArray();
                    EmitFrameAllocation(live, saved.Length);
                    for (int i = 0; i < saved.Length; i++)
                    {
                        SaveOutgoingX(saved[i], i);
                    }

                    owner.MoveRegister(
                        XRegisterTag,
                        append ? index : payload,
                        XRegisterTag,
                        1
                    );
                    owner.MoveToX0(XRegisterTag, append ? payload : index);
                    var at = EmitBranchCall(invoke, location);
                    if (cursor == 0)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            index
                        );
                        for (int i = 1; i < saved.Length; i++)
                        {
                            ReloadOutgoingY(i, saved[i]);
                        }

                        ReloadOutgoingY(0, cursor);
                    }
                    else
                    {
                        const int split = 2;
                        for (int i = 1; i < saved.Length; i++)
                        {
                            if (saved[i] < split || saved[i] >= count - 2)
                            {
                                continue;
                            }

                            ReloadOutgoingY(i, saved[i]);
                        }

                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            index
                        );
                        for (int i = 0; i < saved.Length; i++)
                        {
                            if (saved[i] >= split && saved[i] < count - 2)
                            {
                                continue;
                            }

                            ReloadOutgoingY(i, saved[i]);
                        }
                    }

                    EmitProtectedProjectionTail(next, saved.Length, at);
                };
            }

            Action? ReadResult(Clause row, Erlang.Pattern.Variable? singleton)
            {
                if (row.Body is not Expr.RecordConstruction { Wildcard: null } record)
                {
                    return null;
                }

                var parameters = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < count; i++)
                {
                    if (i == cursor && singleton is null)
                    {
                        continue;
                    }

                    if ((i == cursor ? singleton : row.Patterns[i]) is not Erlang.Pattern.Variable variable
                        || IsWildcard(variable) || !parameters.TryAdd(variable.Name, i == cursor ? count : i))
                    {
                        return null;
                    }
                }

                var fields = RecordExpressions.Create(record).Items;
                var used = new HashSet<int>();
                var calls = new List<(Expr.Call Call, int[] Inputs)>();
                var result = new List<Action>();
                var slots = new Dictionary<int, int>();
                for (int i = 0; i < fields.Count; i++)
                {
                    if (fields[i] is Expr.Call call)
                    {
                        if (call.Arguments.Count == 0 || calls.Count > 0 && call.Arguments.Count != 1
                            || !(HasOrdinaryClosedTryTarget(call) || IsListReverse(call)))
                        {
                            return null;
                        }

                        var inputs = new List<int>();
                        foreach (var argument in call.Arguments)
                        {
                            if (argument is not Expr.Variable v || !parameters.TryGetValue(v.Name, out int reg)
                                || !used.Add(reg) || reg < inputs.Count)
                            {
                                return null;
                            }

                            if (updated.TryGetValue(reg, out var type))
                            {
                                if (inputs.Count != 0 || !consumed.TryAdd(call, (type.Record, type.Width)))
                                {
                                    return null;
                                }
                            }

                            inputs.Add(reg);
                        }

                        if (ReferenceEquals(call, exit) && inputs.Count == 2)
                        {
                            transferred = inputs[0];
                            spine = inputs[1];
                        }

                        int ordinal = calls.Count;
                        calls.Add((call, inputs.ToArray()));
                        result.Add(() =>
                        {
                            if (ordinal == calls.Count - 1)
                            {
                                owner.Operand(XRegisterTag, 0);
                            }
                            else
                            {
                                owner.Operand(YRegisterTag, slots[calls[ordinal + 1].Inputs[0]]);
                            }
                        });
                    }
                    else if (fields[i] is Expr.Variable retained && parameters.TryGetValue(retained.Name, out int register)
                        && used.Add(register))
                    {
                        result.Add(() => owner.Operand(YRegisterTag, slots[register]));
                    }
                    else if (TryFoldSourceConstant(fields[i], out var literal))
                    {
                        result.Add(() => owner.LiteralOperand(literal));
                    }
                    else
                    {
                        return null;
                    }
                }

                if (calls.Count < 2 || !IsListReverse(calls[^1].Call))
                {
                    return null;
                }

                foreach (int register in used.Except(calls[0].Inputs).OrderDescending())
                {
                    slots.Add(register, slots.Count);
                }

                return () =>
                {
                    EmitFrameAllocation(used.Max() + 1, slots.Count);
                    foreach (var (register, slot) in slots)
                    {
                        SaveOutgoingX(register, slot);
                    }

                    for (int i = 0; i < calls[0].Inputs.Length; i++)
                    {
                        if (calls[0].Inputs[i] != i)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                calls[0].Inputs[i],
                                XRegisterTag,
                                i
                            );
                        }
                    }

                    var at = EmitBranchCall(calls[0].Call, location);
                    foreach (var (call, inputs) in calls.Skip(1))
                    {
                        owner.Op(Swap, YRegisterTag, slots[inputs[0]]);
                        owner.Operand(XRegisterTag, 0);
                        at = EmitBranchCall(call, at);
                    }

                    EmitOwnedRecordHeap(fields.Count + 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, fields.Count);
                    foreach (var emit in result)
                    {
                        emit();
                    }

                    owner.EmitFrameReturn(slots.Count);
                };
            }
        }
    }
}
