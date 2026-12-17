using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record VisitorArm(
            EventRecord Record,
            int Child,
            int? Sibling,
            int? Metadata,
            Expr.Call Recur,
            Expr.Call? Right,
            Expr.FunctionReference? Reference,
            Expr.Call? Effect,
            Term? Kind
        );

        private bool TryEmitRecordVisitor(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable acc]
                } fallback || !IndependentVariables([item, acc]) || IsWildcard(acc)
                || !entries.TryGetValue((function.Name, function.Arity), out int self))
            {
                return false;
            }

            bool rebuild = fallback.Body is Expr.Tuple pair && !IsWildcard(item) && MatchesVariables(pair.Items, item, acc);
            if (!rebuild && (fallback.Body is not Expr.Variable variable || variable.Name != acc.Name))
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, VisitorArm>>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable state] }
                    || ReadEventRecord(pattern) is not { } record || record.Count >= RecordUpdateArityLimit
                    || IsWildcard(state) || record.Alias?.Name == state.Name || record.Fields.ContainsKey(state.Name)
                    || ReadVisitorArm(
                        function,
                        row.Body,
                        state,
                        record,
                        rebuild
                    ) is not { } arm)
                {
                    return false;
                }

                if (!groups.TryGetValue(record.Count, out var tags))
                {
                    tags = new SortedDictionary<Atom, VisitorArm>(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(record.Count, tags);
                }
                if (!tags.TryAdd(record.Tag, arm))
                {
                    return false;
                }
            }
            if (groups.Count < 2)
            {
                return false;
            }

            var starts = new Dictionary<int, int>();
            var labels = new Dictionary<(int, Atom), int>();
            foreach (var (width, tags) in groups.Reverse())
            {
                starts.Add(width, Label());
                foreach (var tag in tags.Keys.Reverse())
                {
                    labels.Add((width, tag), tags.Count == 1 ? starts[width] : Label());
                }
            }

            int alternate = Label();
            owner.EmitTupleArityDispatch(alternate, groups.Keys.Select(width => (width, starts[width])).ToArray());
            foreach (var (width, tags) in groups.Reverse())
            {
                Mark(starts[width]);
                owner.EmitTuplePart(0, 0, 2);
                int? shared = null;
                if (tags.Count == 1)
                {
                    owner.EmitAtomTest(2, tags.First().Key.Name, alternate);
                }
                else
                {
                    // A field common to every tag may be read after the
                    // arity test. Retain the carrier if any arm needs it.
                    var first = tags.Values.First();
                    int column = first.Sibling ?? first.Child;
                    if (tags.Values.All(a => (a.Sibling ?? a.Child) == column))
                    {
                        shared = rebuild || tags.Values.Any(a => a.Sibling.HasValue || a.Effect is not null) ? 3 : 0;
                        owner.EmitTuplePart(0, column, shared.Value);
                    }
                    EmitAtomMatrixSelection(2, alternate, tags.Keys.Select(tag => (tag, labels[(width, tag)])));
                }
                foreach (var (tag, arm) in tags.Reverse())
                {
                    if (tags.Count != 1)
                    {
                        Mark(labels[(width, tag)]);
                    }
                    if (rebuild)
                    {
                        EmitRebuildingVisitor(arm, shared, self);
                    }
                    else
                    {
                        EmitFoldingVisitor(arm, shared, self);
                    }
                }
            }

            Mark(alternate);
            if (rebuild)
            {
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 1);
            }
            owner.instructions.WriteByte(Return);

            return true;
        }

        private VisitorArm? ReadVisitorArm(
            FunctionDefinition function,
            Expr body,
            Erlang.Pattern.Variable state,
            EventRecord record,
            bool rebuild
        )
        {
            var bound = record.Fields.Keys.ToHashSet(StringComparer.Ordinal);
            bound.Add(state.Name);
            if (record.Alias is { } alias)
            {
                bound.Add(alias.Name);
            }

            bool Recur(Expr.Call call) => call is { Module: null, DynamicRemote: false, Arguments.Count: 2 }
                && call.Function == function.Name;

            bool Reference(Expr.FunctionReference reference) => reference.Name == function.Name && reference.Arity == 2;

            if (!rebuild)
            {
                Expr.Call? effect = null;
                Term? kind = null;
                if (body is Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.Call
                            {
                                Arguments: [Expr.Literal label, _, Expr.Variable initial]
                            } visit
                        }, var rest]
                    })
                {
                    if (!BindOnce(bound, next) || initial.Name != state.Name || !HasOrdinaryClosedTryTarget(visit))
                    {
                        return null;
                    }
                    effect = visit;
                    kind = label.Value;
                    state = next;
                    body = rest;
                }

                if (body is Expr.Call { Arguments: [Expr.Variable child, Expr.Variable prior] } single
                    && Recur(single) && effect is null && prior.Name == state.Name
                    && record.Fields.TryGetValue(child.Name, out int field))
                {
                    return new(
                        record,
                        field,
                        null,
                        null,
                        single,
                        null,
                        null,
                        null,
                        null
                    );
                }
                if (body is Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.FoldLeft or ListModuleNames.FoldRight,
                        DynamicRemote: false, Arguments: [Expr.FunctionReference callback, Expr.Variable seed, Expr.Variable list]
                    } fold
                    && Reference(callback) && seed.Name == state.Name && record.Fields.TryGetValue(list.Name, out int column)
                    && (effect is null || effect.Arguments[1] is Expr.Variable input && input.Name == list.Name))
                {
                    return new(
                        record,
                        column,
                        null,
                        null,
                        fold,
                        null,
                        callback,
                        effect,
                        kind
                    );
                }

                if (body is Expr.Call
                    {
                        Arguments: [Expr.Variable last,
                    Expr.Call { Arguments: [Expr.Variable head, Expr.Variable start] } inner]
                    } outer
                    && Recur(outer) && Recur(inner) && start.Name == state.Name
                    && effect?.Arguments[1] is Expr.List { Items: [Expr.Variable a, Expr.Variable b], Tail: null }
                    && head.Name == a.Name && last.Name == b.Name && record.Fields.TryGetValue(a.Name, out int left)
                    && record.Fields.TryGetValue(b.Name, out int right) && left < right)
                {
                    return new(
                        record,
                        left,
                        right,
                        null,
                        inner,
                        outer,
                        null,
                        effect,
                        kind
                    );
                }

                return null;
            }

            if (record.Alias is null || body is not Expr.Sequence { Items: var sequence }
                || sequence.Count is not (2 or 3) || sequence[0] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable mapped, Erlang.Pattern.Variable accumulator] },
                    Value: Expr.Call first
                } || !BindOnce(bound, mapped, accumulator))
            {
                return null;
            }

            int index;
            Expr.FunctionReference? reference = null;
            if (first is
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.MapFoldLeft or ListModuleNames.MapFoldRight,
                    DynamicRemote: false, Arguments: [Expr.FunctionReference fun, Expr.Variable initialMap, Expr.Variable children]
                }
                && Reference(fun) && initialMap.Name == state.Name && record.Fields.TryGetValue(children.Name, out index))
            {
                reference = fun;
            }
            else if (!Recur(first) || first.Arguments is not [Expr.Variable childValue, Expr.Variable priorState]
                || priorState.Name != state.Name || !record.Fields.TryGetValue(childValue.Name, out index))
            {
                return null;
            }

            Expr.Call? second = null;
            int? sibling = null;
            string? replacement = null;
            if (sequence.Count == 3)
            {
                if (reference is not null || sequence[1] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable changed, Erlang.Pattern.Variable after] },
                        Value: Expr.Call { Arguments: [Expr.Variable nextChild, Expr.Variable argument] } step
                    }
                    || !BindOnce(bound, changed, after) || !Recur(step) || argument.Name != accumulator.Name
                    || !record.Fields.TryGetValue(nextChild.Name, out int position) || position <= index)
                {
                    return null;
                }
                replacement = changed.Name;
                second = step;
                sibling = position;
                accumulator = after;
            }

            Expr.RecordUpdate update;
            Expr.Call? finish = null;
            Term? marker = null;
            int? metadata = null;
            if (sequence[^1] is Expr.Tuple { Items: [Expr.RecordUpdate result, Expr.Variable kept] }
                && kept.Name == accumulator.Name && second is null)
            {
                update = result;
            }
            else if (sequence[^1] is Expr.Call
            {
                Arguments: [Expr.Literal type, var source, Expr.Variable annotation,
                Expr.RecordUpdate rewritten, Expr.Variable output]
            } tail && output.Name == accumulator.Name
                && HasOrdinaryClosedTryTarget(tail) && HasFixedTupleCallResult(tail, 2)
                && record.Fields.TryGetValue(annotation.Name, out int meta)
                && (sibling is null
                    ? reference is not null && source is Expr.Variable elements && record.Fields.GetValueOrDefault(elements.Name) == index
                    : source is Expr.List { Items: [Expr.Variable x, Expr.Variable y], Tail: null }
                        && record.Fields.GetValueOrDefault(x.Name) == index && record.Fields.GetValueOrDefault(y.Name) == sibling))
            {
                finish = tail;
                marker = type.Value;
                metadata = meta;
                update = rewritten;
            }
            else
            {
                return null;
            }

            if (update.Name != record.Tag.Name || update.Arity != record.Count
                || update.Value is not Expr.Variable original || original.Name != record.Alias.Name
                || update.Fields.Count != sequence.Count - 1 || update.Fields[0].Index != index
                || update.Fields[0].Value is not Expr.Variable value || value.Name != mapped.Name
                || sibling.HasValue && (update.Fields[1].Index != sibling
                    || update.Fields[1].Value is not Expr.Variable saved || saved.Name != replacement))
            {
                return null;
            }

            return new(
                record,
                index,
                sibling,
                metadata,
                first,
                second,
                reference,
                finish,
                marker
            );
        }

        private void EmitFoldingVisitor(VisitorArm arm, int? shared, int self)
        {
            if (arm.Effect is null)
            {
                if (arm.Reference is null)
                {
                    if (shared is int register)
                    {
                        if (register != 0)
                        {
                            owner.MoveToX0(XRegisterTag, register);
                        }
                    }
                    else
                    {
                        owner.EmitTuplePart(0, arm.Child, 0);
                    }
                    EmitTailLocal(self, 2, null);

                    return;
                }

                owner.EmitClosureAllocation(0, shared == 3 ? 4 : 2, 1);
                if (shared is int ready)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        ready,
                        XRegisterTag,
                        2
                    );
                    owner.EmitDeclaredFunctionReference(arm.Reference, self, 0);
                }
                else
                {
                    owner.EmitDeclaredFunctionReference(arm.Reference, self, 2);
                    owner.EmitTuplePart(0, arm.Child, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                }
                EmitPreparedTail(arm.Recur, location);

                return;
            }

            if (arm.Sibling is int sibling)
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 2 * ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, shared.HasValue ? 4 : 2);
                if (shared is int right)
                {
                    SaveOutgoingX(right, 1);
                }
                else
                {
                    owner.EmitTuplePart(0, sibling, 3);
                    SaveOutgoingX(3, 1);
                }
                owner.EmitTuplePart(
                    0,
                    arm.Child,
                    0,
                    XRegisterTag,
                    YRegisterTag
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            else
            {
                EmitFrameAllocation(shared.HasValue ? 4 : 2, 1);
                if (shared is int register)
                {
                    SaveOutgoingX(register, 0);
                }
                else
                {
                    owner.EmitTuplePart(
                        0,
                        arm.Child,
                        0,
                        XRegisterTag,
                        YRegisterTag
                    );
                }
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(0, 1);
            }

            owner.EmitConstant(arm.Kind!, 0);
            var at = EmitBranchCall(arm.Effect, location);
            if (arm.Reference is { } callback)
            {
                owner.EmitClosureAllocation(0, 1, 1);
                owner.EmitDeclaredFunctionReference(callback, self, 1);
                ReloadOutgoingY(0, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitBranchTail(arm.Recur, 1, at);

                return;
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(arm.Recur, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitTailLocal(self, 2, 1);
        }

        private void EmitRebuildingVisitor(VisitorArm arm, int? shared, int self)
        {
            int width = arm.Record.Count;
            int words = width + 1;
            int live = shared.HasValue ? 4 : 2;
            if (arm.Right is { } second && arm.Sibling is int sibling)
            {
                EmitFrameAllocation(live, 4);
                EmitFrameInitialization(0, 1);
                if (shared is int right)
                {
                    SaveOutgoingX(right, 2);
                }
                else
                {
                    owner.EmitTuplePart(
                        0,
                        sibling,
                        2,
                        XRegisterTag,
                        YRegisterTag
                    );
                }

                SaveOutgoingX(0, 3);
                owner.EmitTuplePart(
                    0,
                    arm.Child,
                    1,
                    XRegisterTag,
                    YRegisterTag
                );
                ReloadOutgoingY(1, 0);
                var at = EmitBranchCall(arm.Recur, location);
                owner.EmitTuplePart(
                    0,
                    0,
                    0,
                    XRegisterTag,
                    YRegisterTag
                );
                owner.EmitTuplePart(0, 1, 1);
                ReloadOutgoingY(2, 0);
                EmitBranchCall(second, at);
                EmitOwnedRecordHeap(words + 2 * ConsHeapWords, 1);
                owner.EmitTuplePart(0, 0, 1);
                EmitStackRecordUpdateTo(
                    width,
                    3,
                    1,
                    false,
                    (arm.Child, YRegisterTag, 0, 0),
                    (sibling, XRegisterTag, 1, 0)
                );
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 2);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 2, 2);
                owner.EmitTuplePart(0, 1, 4);
                owner.EmitTuplePart(
                    3,
                    arm.Metadata!.Value,
                    0,
                    YRegisterTag
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(arm.Kind!, 0);
                EmitTailLocal(entries[(arm.Effect!.Function, 5)], 5, 4);

                return;
            }

            int frame = arm.Effect is null ? 1 : 2;
            if (arm.Reference is { } reference)
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, frame);
                owner.EmitClosureHeap(0, live, 1);
                SaveOutgoingX(0, frame - 1);
                owner.EmitDeclaredFunctionReference(reference, self, 0);
                if (frame == 2)
                {
                    owner.EmitTuplePart(
                        1,
                        arm.Child,
                        0,
                        YRegisterTag,
                        YRegisterTag
                    );
                    ReloadOutgoingY(0, 2);
                }
                else if (shared is int register)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        register,
                        XRegisterTag,
                        2
                    );
                }
                else
                {
                    owner.EmitTuplePart(
                        0,
                        arm.Child,
                        2,
                        YRegisterTag
                    );
                }
            }
            else
            {
                EmitFrameAllocation(live, 1);
                SaveOutgoingX(0, 0);
                if (shared is int register)
                {
                    owner.MoveToX0(XRegisterTag, register);
                }
                else
                {
                    owner.EmitTuplePart(0, arm.Child, 0);
                }
            }

            EmitBranchCall(arm.Recur, location);
            EmitOwnedRecordHeap(words + (frame == 1 ? 3 : 0), 1);
            owner.EmitTuplePart(0, 0, 1);
            int type = arm.Reference is null ? 0 : ProperListTypeBits;
            EmitStackRecordUpdateTo(
                width,
                frame - 1,
                frame == 1 ? 1 : 3,
                true,
                (arm.Child, XRegisterTag, 1, type)
            );
            if (arm.Effect is { } finish)
            {
                owner.EmitTuplePart(0, 1, 4);
                owner.EmitTuplePart(
                    1,
                    arm.Metadata!.Value,
                    2,
                    YRegisterTag
                );
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(arm.Kind!, 0);
                EmitTailLocal(entries[(finish.Function, 5)], 5, 2);

                return;
            }

            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        private sealed record CallbackArm(
            int InnerCount,
            int FailureCount,
            Action<int, int> Emit,
            Action<int>? EmitFailures = null
        );

        private bool TryEmitCallbackMatrix(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity != 2 || function.Clauses.Count < 4 || function.Clauses[^1] is not
                { Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable fallback] } other
                || !DistinctBindings(input, fallback) || ReadCallbackAction(
                    other.Body,
                    fallback,
                    [input],
                    null,
                    true
                ) is not { } unknown)
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, CallbackArm>>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable state] } || IsWildcard(state))
                {
                    return false;
                }

                Erlang.Pattern.Variable? whole = null;
                if (pattern is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var bound, out pattern) || !DistinctBindings(state, bound))
                    {
                        return false;
                    }

                    whole = bound;
                }

                if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                    || tuple.Items.Count is < 2 or > 4 || !IndependentVariables(tuple.Items.Skip(1), whole is null ? [state] : [state, whole]))
                {
                    return false;
                }

                var fields = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                var plan = ReadCallbackAction(
                    row.Body,
                    state,
                    fields,
                    whole,
                    false
                );
                if (plan is null)
                {
                    return false;
                }

                if (!groups.TryGetValue(tuple.Items.Count, out var tags))
                {
                    tags = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(tuple.Items.Count, tags);
                }
                if (!tags.TryAdd(tag, plan))
                {
                    return false;
                }
            }

            if (groups.Count < 2 || groups.Any(pair => (pair.Key == 4) != (pair.Value.Count == 1)))
            {
                return false;
            }

            var starts = new Dictionary<int, int>();
            var labels = new Dictionary<CallbackArm, (int Start, int Body, int Failures)>();
            foreach (var (width, tags) in groups.Reverse())
            {
                starts[width] = Label();
                foreach (var arm in tags.Values.Reverse())
                {
                    int start = tags.Count == 1 ? starts[width] : Label();
                    int body = owner.nextLabel;
                    owner.nextLabel += arm.InnerCount;
                    labels.Add(arm, (start, body, 0));
                }
            }

            int alternate = Label();
            var arms = groups.Reverse().SelectMany(pair => pair.Value.Values.Reverse()).ToArray();
            foreach (var arm in arms)
            {
                var (start, body, _) = labels[arm];
                labels[arm] = (start, body, owner.nextLabel);
                owner.nextLabel += arm.FailureCount;
            }

            owner.EmitTupleArityDispatch(alternate, groups.Keys.Select(width => (width, starts[width])).ToArray());
            foreach (var (width, tags) in groups.Reverse())
            {
                Mark(starts[width]);
                owner.EmitTuplePart(0, 0, 2);
                if (tags.Count == 1)
                {
                    owner.EmitAtomTest(2, tags.First().Key.Name, alternate);
                }
                else
                {
                    for (int i = 1; i < width; i++)
                    {
                        owner.EmitTuplePart(0, i, i + 2);
                    }

                    EmitAtomMatrixSelection(2, alternate, tags.Select(pair => (pair.Key, labels[pair.Value].Start)));
                }

                foreach (var arm in tags.Values.Reverse())
                {
                    var (start, body, failures) = labels[arm];
                    if (tags.Count != 1)
                    {
                        Mark(start);
                    }

                    arm.Emit(body, failures);
                }
            }

            Mark(alternate);
            unknown.Emit(0, 0);
            foreach (var arm in arms)
            {
                arm.EmitFailures?.Invoke(labels[arm].Failures);
            }

            return true;
        }

        private CallbackArm? ReadCallbackAction(
            Expr expression,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable[] fields,
            Erlang.Pattern.Variable? alias,
            bool fallback
        )
        {
            if (!fallback && fields.Length == 1 && alias is null && !IsWildcard(fields[0]) && expression is Expr.Case choice)
            {
                return ReadConditionalCallback(choice, state, fields[0]);
            }
            if (!fallback && fields.Length < 3 && alias is null && expression is Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable kept] }
                && kept.Name == state.Name)
            {
                return new(
                    0,
                    0,
                    (_, _) =>
                {
                    EmitOwnedRecordHeap(3, 2);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(tag.Value);
                    owner.Operand(XRegisterTag, 1);
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                }
                );
            }

            if (expression is not Expr.Sequence { Items: [var effect, Expr.Tuple { Items: [Expr.Literal status, var output] }] }
                || fields.Any(IsWildcard))
            {
                return null;
            }

            if (!fallback && alias is null && output is Expr.RecordUpdate { Value: Expr.Variable basis, Fields: [var change] } update
                && basis.Name == state.Name && update.Arity < RecordUpdateArityLimit && change.Index > 0 && change.Index < update.Arity)
            {
                return ReadCallbackUpdate(
                    effect,
                    state,
                    fields,
                    status.Value,
                    update,
                    change
                );
            }

            if (output is not Expr.Variable retained || retained.Name != state.Name || fields.Length > 2)
            {
                return null;
            }

            if (alias is not null && fields.Length == 2 && effect is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal id, Expr.Variable eventValue] } record, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Variable same], Body: Expr.Literal },
                    { Guard: null, Patterns: [var any], Body: Expr.Call notify }]
                }
                && eventValue.Name == alias.Name && same.Name == alias.Name && IsWildcard(any)
                && MatchesVariables(notify.Arguments, fields) && TryResolveOrdinaryCallTarget(record, out _)
                && TryResolveOrdinaryCallTarget(notify, out _))
            {
                return new(
                    1,
                    0,
                    (join, _) =>
                {
                    EmitFrameAllocation(5, 4);
                    SaveOutgoingX(3, 0);
                    SaveOutgoingX(4, 1);
                    SaveOutgoingX(1, 2);
                    SaveOutgoingX(0, 3);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(id.Value, 0);
                    var previous = EmitBranchCall(record, location);
                    owner.Op(ExactNotEqualTest, LabelTag, join);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitTypedRegister(3, TupleTypeBits, registerTag: YRegisterTag);
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(0, 0);
                    owner.EmitSlotKills([0, 1, 3]);
                    EmitBranchCall(notify, previous);
                    Mark(join);
                    EmitSavedStateResult(status.Value, 4, 2);
                }
                );
            }

            if (effect is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            int live = fallback ? 2 : fields.Length + 3;
            if (fields.Length == 2 && MatchesVariables(call.Arguments, fields))
            {
                return new(
                    0,
                    0,
                    (_, _) =>
                {
                    EmitFrameAllocation(live, 1);
                    SaveOutgoingX(1, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                    owner.MoveToX0(XRegisterTag, 3);
                    EmitBranchCall(call, location);
                    EmitSavedStateResult(status.Value, 1, 0);
                }
                );
            }
            if (call.Arguments is not [var text, Expr.List { Tail: null } list] || !MatchesVariables(list.Items, fields)
                || !AttributeLiteral.TryNormalizeConstant(text, out var message))
            {
                return null;
            }

            return new(
                0,
                0,
                (_, _) =>
            {
                EmitFrameAllocation(live, 1, fields.Length * ConsHeapWords);
                SaveOutgoingX(1, 0);
                if (fields.Length == 2)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 4), null, 0);
                }

                EmitBranchCons(() => owner.Operand(XRegisterTag, fallback ? 0 : 3), fields.Length == 2 ? 0 : null, 1);
                owner.EmitConstant(message, 0);
                EmitBranchCall(call, location);
                EmitSavedStateResult(status.Value, 1, 0);
            }
            );
        }

        private CallbackArm? ReadCallbackUpdate(
            Expr effect,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable[] fields,
            Term tag,
            Expr.RecordUpdate update,
            RecordUpdateField change
        )
        {
            if (fields.Length == 3 && effect is Expr.Call { Arguments: [_, _, _, Expr.RecordAccess access] } call
                && MatchesVariables(call.Arguments.Take(3).ToArray(), fields) && TryResolveOrdinaryCallTarget(call, out _)
                && Matches(access) && change.Value is Expr.Literal value)
            {
                return new(
                    0,
                    1,
                    (_, bad) =>
                {
                    owner.EmitRecordTest(
                        bad,
                        XRegisterTag,
                        1,
                        Term.A(access.Name),
                        access.Arity
                    );
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitTuplePart(1, access.Index, 3);
                    owner.EmitTuplePart(0, 1, 1);
                    owner.EmitTuplePart(0, 2, 2);
                    owner.EmitTuplePart(0, 3, 0);
                    owner.Op(Swap, XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                    EmitBranchCall(call, location);
                    EmitOwnedRecordHeap(update.Arity + 1 + 3, 0);
                    EmitOwnedRecordUpdate(
                        update.Arity,
                        YRegisterTag,
                        0,
                        0,
                        [(change.Index, 0, 0, value.Value)]
                    );
                    EmitCallbackPair(tag);
                    owner.EmitFrameReturn(1);
                },
                    bad => Failure(bad, access)
                );
            }

            if (fields.Length == 1 && effect is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result,
                    Value: Expr.List { Items: [Expr.Variable head], Tail: Expr.RecordAccess read }
                }
                && DistinctBindings(state, fields[0], result) && fields[0].Name == head.Name && Matches(read)
                && change.Value is Expr.Variable next && next.Name == result.Name)
            {
                return new(
                    0,
                    1,
                    (_, bad) =>
                {
                    owner.EmitRecordTest(
                        bad,
                        XRegisterTag,
                        1,
                        Term.A(read.Name),
                        read.Arity
                    );
                    EmitOwnedRecordHeap(ConsHeapWords + update.Arity + 1 + 3, 4);
                    owner.EmitTuplePart(1, read.Index, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 0, 0);
                    owner.Op(UpdateRecord, AtomTag, owner.Intern(CopyFreshRecordUpdateHint));
                    owner.Operand(BeamWire.UnsignedTag, update.Arity);
                    owner.EmitTypedRegister(1, TupleTypeBits);
                    owner.Operand(XRegisterTag, 0);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, change.Index + 1);
                    owner.EmitTypedRegister(0, ConsTypeBits);
                    EmitCallbackPair(tag);
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                },
                    bad => Failure(bad, read)
                );
            }

            return null;

            bool Matches(Expr.RecordAccess field) => field.Value is Expr.Variable input && input.Name == state.Name
                && field.Name == update.Name && field.Arity == update.Arity;

            void Failure(int bad, Expr.RecordAccess field)
            {
                Mark(bad);
                if (field.SourceLine > 0)
                {
                    owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
                }

                owner.Op(BadRecord, XRegisterTag, 1);
            }
        }

        private void EmitCallbackPair(Term tag)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
        }

        private sealed record CallbackChange(
            Expr.Call Call,
            Expr.RecordAccess Field,
            int Index,
            Term Status
        );

        private CallbackChange? ReadCallbackChange(
            Expr match,
            Expr output,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable item,
            params Erlang.Pattern.Variable[] bound
        )
        {
            if (match is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable computed, Value: Expr.Call
                    { Arguments: [Expr.Variable argument, Expr.RecordAccess { Value: Expr.Variable basis } field] } call
                }
                || output is not Expr.Tuple
                {
                    Items: [Expr.Literal status, Expr.RecordUpdate
                    {
                        Value: Expr.Variable original,
                        Fields: [{ Index: var index, Value: Expr.Variable result }]
                    } update]
                }
                || !DistinctBindings([state, item, computed, .. bound]) || !TryResolveOrdinaryCallTarget(call, out _)
                || item.Name != argument.Name || basis.Name != state.Name || original.Name != state.Name || result.Name != computed.Name
                || update.Name != field.Name || update.Arity != field.Arity || index <= 0 || index >= update.Arity || update.Arity >= RecordUpdateArityLimit)
            {
                return null;
            }

            return new(
                call,
                field,
                index,
                status.Value
            );
        }

        private CallbackArm? ReadConditionalCallback(Expr.Case choice, Erlang.Pattern.Variable state, Erlang.Pattern.Variable item)
        {
            if (choice.Value is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Call { Arguments: [Expr.Literal flag] } test,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable input,
                        Right: Expr.Call { Function: AutoImportNames.Node, Arguments.Count: 0 } node
                    }
                }
                || !TryResolveOrdinaryCallTarget(test, out _) || input.Name != item.Name || !owner.ResolvesErlangBif(node)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || no is not Expr.Sequence { Items: [var replace, var result] }
                || ReadCallbackChange(
                    replace,
                    result,
                    state,
                    item
                ) is not { } direct
                || yes is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal key] } lookup, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom first }, Erlang.Pattern.Literal { Value: Atom second }] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable description, Value: var text },
                            Expr.Call
                            {
                                Arguments: [Expr.Variable message, Expr.List { Items: [Expr.Variable value], Tail: null },
                                Expr.Literal detail, Expr.RecordAccess { Value: Expr.Variable source } field]
                            } report,
                            Expr.Try
                            {
                                Clauses.Count: 0, After: null, Body: Expr.Call
                                {
                                    Arguments: [Expr.Call { Arguments: [Expr.Literal id] } get,
                                Expr.Literal reason]
                                } send, Catches: [
                                    {
                                        Guard: null, Patterns: [
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom exception }, var cause, var stack] }], Body: Expr.Literal
                                    }]
                            },
                            Expr.Tuple { Items: [Expr.Literal status, Expr.Variable retained] }]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable module, Erlang.Pattern.Variable operation] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable title, Value: var label },
                            Expr.Call { Arguments: [Expr.Variable formatted, Expr.List { Items: [Expr.Variable subject], Tail: null }] } notice,
                            Expr.Case
                            {
                                Value: Expr.Try
                                {
                                    Clauses.Count: 0, After: null,
                                    Body: Expr.Call
                                    {
                                        Arguments: [Expr.Variable m, Expr.Variable f,
                                    Expr.List { Items: [Expr.Variable arg], Tail: null }]
                                    } invoke, Catches: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, Erlang.Pattern.Variable why, var trace] }],
                                        Body: Expr.Tuple { Items: [Expr.Literal caught, Expr.Variable wrapped] }
                                    }]
                                },
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom failed },
                                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom missing }, var extra] }]
                                    }],
                                    Body: Expr.Call { Arguments: [Expr.Variable m2, Expr.Variable f2, var empty] } retry
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom failure },
                                        Erlang.Pattern.Variable error]
                                    }], Body: Expr.Call { Function: AutoImportNames.Exit, Arguments: [Expr.Variable thrown] } exit
                                },
                                { Guard: null, Patterns: [var other], Body: Expr.Literal }]
                            },
                            var change, var next]
                        }
                    }]
                } selector
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !DistinctBindings(state, item, description)
                || !AttributeLiteral.TryNormalizeConstant(text, out var panic) || message.Name != description.Name
                || value.Name != item.Name || source.Name != state.Name || retained.Name != state.Name
                || !TryResolveOrdinaryCallTarget(report, out _) || !TryResolveOrdinaryCallTarget(get, out _)
                || !TryResolveOrdinaryCallTarget(send, out _) || !IsWildcard(cause) || !IsWildcard(stack)
                || !DistinctBindings(
                    state,
                    item,
                    module,
                    operation,
                    title,
                    why
                ) || !DistinctBindings(
                    state,
                    item,
                    module,
                    operation,
                    title,
                    error
                )
                || !AttributeLiteral.TryNormalizeConstant(label, out var warning) || formatted.Name != title.Name || subject.Name != item.Name
                || !TryResolveOrdinaryCallTarget(notice, out _) || !IsExpandedApply(invoke) || !IsExpandedApply(retry)
                || m.Name != module.Name || f.Name != operation.Name || arg.Name != item.Name || m2.Name != module.Name || f2.Name != operation.Name
                || !IsNilExpression(empty) || !IsWildcard(kind) || !IsWildcard(trace) || wrapped.Name != why.Name || !failed.Equals(failure)
                || !IndependentVariables(
                    [extra],
                    state,
                    item,
                    module,
                    operation,
                    title
                ) || !IsWildcard(other)
                || error.Name != thrown.Name || !owner.ResolvesErlangBif(exit)
                || ReadCallbackChange(
                    change,
                    next,
                    state,
                    item,
                    module,
                    operation,
                    title
                ) is not { } after)
            {
                return null;
            }

            return new(
                11,
                4,
                Emit,
                Failures
            );

            void Emit(int start, int bad)
            {
                int active = start;
                int handler = start + 1;
                int success = start + 2;
                int propagate = start + 3;
                int custom = start + 4;
                int recover = start + 5;
                int check = start + 6;
                int stop = start + 7;
                int resume = start + 8;
                int ordinary = start + 9;
                int invalid = start + 10;
                EmitFrameAllocation(4, 5);
                owner.EmitSlotKills([0, 1, 4]);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(1, 3);
                owner.EmitConstant(flag.Value, 0);
                var at = EmitBranchCall(test, location);
                EmitBooleanSelector(active, ordinary, invalid);
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, node.Function, 0));
                owner.Operand(XRegisterTag, 0);
                owner.Op(ExactNotEqualTest, LabelTag, ordinary);
                owner.Operand(YRegisterTag, 2);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.EmitConstant(key.Value, 0);
                var previous = EmitBranchCall(lookup, at);
                EmitTupleArityGuard(0, 2, bad + 2);
                SaveRequestField(0, 0, 1);
                SaveRequestField(0, 1, 0);
                owner.Op(ExactEqualTest, LabelTag, custom);
                owner.Operand(YRegisterTag, 1);
                owner.LiteralOperand(first);
                owner.Op(ExactEqualTest, LabelTag, custom);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(second);
                owner.EmitRecordTest(
                    bad,
                    YRegisterTag,
                    3,
                    Term.A(field.Name),
                    field.Arity
                );
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 1);
                EmitSavedTuplePart(
                    3,
                    field.Index,
                    XRegisterTag,
                    3
                );
                owner.EmitConstant(detail.Value, 2);
                owner.EmitSlotKills([0, 1, 2]);
                owner.EmitConstant(panic, 0);
                var protection = EmitBranchCall(report, previous);
                owner.Op(TryEnter, YRegisterTag, 4);
                owner.Operand(LabelTag, handler);
                owner.EmitConstant(id.Value, 0);
                protection = EmitBranchCall(get, protection);
                owner.EmitConstant(reason.Value, 1);
                EmitBranchCall(send, protection);
                owner.Op(TryEnd, YRegisterTag, 4);
                JumpTo(success);
                Mark(handler);
                owner.Op(TryCase, YRegisterTag, 4);
                owner.Op(ExactEqualTest, LabelTag, propagate);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(exception);
                Mark(success);
                EmitSavedStateResult(status.Value, 5, 3);
                Mark(propagate);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                Mark(custom);
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 1);
                owner.EmitConstant(warning, 0);
                previous = EmitBranchCall(notice, previous);
                owner.Op(TryEnter, YRegisterTag, 4);
                owner.Operand(LabelTag, recover);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 0);
                owner.EmitCallLine(invoke, previous);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
                owner.Op(TryEnd, YRegisterTag, 4);
                JumpTo(check);
                Mark(recover);
                owner.Op(TryCase, YRegisterTag, 4);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(caught.Value);
                owner.Operand(XRegisterTag, 1);
                Mark(check);
                owner.EmitCatchTagTest(0, failed.Name, resume);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitCatchTagTest(0, missing.Name, stop);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([0, 1]);
                owner.EmitCallLine(retry, previous);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
                JumpTo(resume);
                Mark(stop);
                EmitBranchTail(exit, 5, previous);
                Mark(resume);
                Update(after, bad + 1, previous);
                Mark(ordinary);
                Update(direct, bad + 3, at);
                Mark(invalid);
                EmitTaggedRegisterResult(Term.A(ErlangErrorReasons.BadArgument));
                owner.EmitLine(at);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 5);
            }

            void Update(CallbackChange plan, int bad, BeamSourceLocation previous)
            {
                owner.EmitRecordTest(
                    bad,
                    YRegisterTag,
                    3,
                    Term.A(plan.Field.Name),
                    plan.Field.Arity
                );
                EmitSavedTuplePart(
                    3,
                    plan.Field.Index,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(2, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    3,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(4, 1);
                EmitBranchCall(plan.Call, previous);
                EmitOwnedRecordHeap(plan.Field.Arity + 1 + 3, 1);
                EmitOwnedRecordUpdate(
                    plan.Field.Arity,
                    YRegisterTag,
                    0,
                    0,
                    [(plan.Index, XRegisterTag, 0, null)]
                );
                EmitCallbackPair(plan.Status);
                owner.EmitFrameReturn(1);
            }

            void Failures(int bad)
            {
                Mark(bad);
                EmitSavedRecordFailure(field, 3);
                Mark(bad + 1);
                EmitSavedRecordFailure(after.Field, 3);
                Mark(bad + 2);
                EmitCaseEnd(CaseSourceLocation(selector));
                Mark(bad + 3);
                EmitSavedRecordFailure(direct.Field, 3);
            }
        }
    }
}
