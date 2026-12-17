using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedFormatting(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity == 2 && TryEmitRecordFormatting(function)
                || function.Arity is 1 or 2 && TryEmitTaggedFormatColumns(function, failure);
        }

        private sealed record FormatColumn(
            int Arity,
            Atom Key,
            bool Whole,
            bool NeedsLast,
            Action<int, int, int> Emit
        );

        private bool TryEmitTaggedFormatColumns(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 2)
            {
                return false;
            }

            var columns = new List<FormatColumn>();
            Action? fallback = null;
            foreach (var clause in function.Clauses)
            {
                if (clause.Guard is not null)
                {
                    return false;
                }

                if (clause.Patterns[0] is AliasPattern alias && function.Arity == 1)
                {
                    if (ReadTaggedAliasFormat(function, clause, alias) is not { } retained)
                    {
                        return false;
                    }

                    columns.Add(retained);
                }
                else if (clause.Patterns[0] is Erlang.Pattern.Tuple tuple)
                {
                    if (ReadFormatColumn(clause, tuple) is not { } row)
                    {
                        return false;
                    }

                    columns.Add(row);
                }
                else if (ReferenceEquals(clause, function.Clauses[^1]) && HasUnconditionalParameters(clause)
                    && clause.Patterns[0] is Erlang.Pattern.Variable input && !IsWildcard(input)
                    && ReadFormattingAppend(clause.Body, out var prefix, out var conversion)
                    && ReadSmallFormatPrefix(prefix) is { } items
                    && conversion is Expr.Call call && MatchesVariables(call.Arguments, input)
                    && TryResolveOrdinaryCallTarget(call, out _))
                {
                    fallback = () =>
                    {
                        EmitFrameAllocation(1, 0);
                        EmitBranchCall(call, location);
                        EmitSmallFormatPrefix(items);
                        owner.EmitFrameReturn(0);
                    };
                }
                else
                {
                    return false;
                }
            }

            if (columns.Select(column => column.Arity).Distinct().Count() != 2
                || columns.Select(column => column.Whole).Distinct().Count() != 1
                || columns.Select(column => (column.Arity, column.Key)).Distinct().Count() != columns.Count
                || columns[0].Whole && fallback is not null)
            {
                return false;
            }

            // Group disjoint tuple arities, then disjoint literal heads. For a
            // unique head the first payload projection can remain in the leaf.
            var groups = columns.GroupBy(column => column.Arity).OrderByDescending(group => group.Key)
                .Select(group => (Arity: group.Key, Start: Label(), Rows: group.OrderByDescending(
                    item => item.Key, Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)))
                    .Select(item => (Column: item, Target: group.Count() == 1 ? 0 : Label())).ToArray())).ToArray();
            int other = fallback is null ? failure : Label();
            owner.EmitTupleArityDispatch(other, groups.Reverse().Select(group => (group.Arity, group.Start)).ToArray());
            foreach (var group in groups)
            {
                Mark(group.Start);
                int tag = function.Arity;
                int first = group.Rows.Length == 1 || group.Rows[0].Column.Whole ? 0 : tag + 1;
                int last = group.Rows.Any(item => item.Column.NeedsLast) ? Math.Max(first, tag) + 1 : 0;
                owner.EmitTuplePart(0, 0, tag);
                if (first > 0)
                {
                    owner.EmitTuplePart(0, 1, first);
                }

                if (last > 0)
                {
                    owner.EmitTuplePart(0, 2, last);
                }

                if (group.Rows.Length == 1)
                {
                    owner.EmitAtomTest(tag, group.Rows[0].Column.Key.Name, other);
                }
                else
                {
                    EmitLiteralBranches(tag, other, group.Rows.Select(row => ((Term)row.Column.Key, row.Target)).ToArray());
                }

                foreach (var row in group.Rows)
                {
                    if (row.Target != 0)
                    {
                        Mark(row.Target);
                    }

                    row.Column.Emit(first, last, Math.Max(function.Arity, Math.Max(first, last) + 1));
                }
            }

            if (fallback is not null)
            {
                Mark(other);
                fallback();
            }

            return true;
        }

        private FormatColumn? ReadTaggedAliasFormat(FunctionDefinition function, Clause row, AliasPattern alias)
        {
            if (!ReadEventState(alias, out var whole, out var fields)
                || fields is not [Erlang.Pattern.Literal { Value: Atom key }, var ignored, ..]
                || !IsWildcard(ignored) || IsWildcard(whole) || fields.Count > 3)
            {
                return null;
            }

            if ((fields.Count == 2 || IsWildcard(fields[2]))
                && row.Body is Expr.Tuple { Items: [Expr.Literal { Value: Atom status }, Expr.Call convert] }
                && MatchesVariables(convert.Arguments, whole) && TryResolveOrdinaryCallTarget(convert, out _))
            {
                return new(
                    fields.Count,
                    key,
                    true,
                    false,
                    (_, _, _) =>
                {
                    EmitFrameAllocation(1, 0);
                    EmitBranchCall(convert, location);
                    EmitOwnedRecordHeap(3, 1);
                    EmitWrappingPair(status, 0);
                    owner.EmitFrameReturn(0);
                }
                );
            }

            // Every successful return of this recursive function is a pair.
            // Refuse an alias column if any other return changes that invariant.
            if (fields is not [_, _, Erlang.Pattern.Variable nested]
                || row.Body is not Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, var discarded] },
                        Value: Expr.Call { Module: null, DynamicRemote: false } recur
                    }, Expr.Tuple { Items: [Expr.Variable copied, Expr.Call render] }]
                }
                || !DistinctBindings(whole, nested, first) || !IsWildcard(discarded)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, nested)
                || !entries.ContainsKey((function.Name, function.Arity))
                || copied.Name != first.Name || !MatchesVariables(render.Arguments, whole)
                || !TryResolveOrdinaryCallTarget(render, out _))
            {
                return null;
            }

            return new(
                fields.Count,
                key,
                true,
                true,
                (_, last, live) =>
            {
                EmitFrameAllocation(live, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, last);
                var at = EmitBranchCall(recur, location);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCall(render, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(
                    0,
                    0,
                    1,
                    YRegisterTag
                );
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
            );
        }

        private static Term[]? ReadSmallFormatPrefix(Expr expression) =>
            AppendPrefix(expression) is { Count: > 0 and <= MaximumFoldedLiteralAppendLength } items
            && items.All(item => item is Expr.Literal) ? items.Cast<Expr.Literal>().Select(item => item.Value).ToArray() : null;

        private void EmitSmallFormatPrefix(Term[] prefix)
        {
            EmitOwnedRecordHeap(ConsHeapWords * prefix.Length, 1);
            for (int index = prefix.Length - 1; index >= 0; index--)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix[index]), 0, 0);
            }
        }

        private Expr.Call[]? ReadFormattingCalls(Expr body, params Erlang.Pattern.Variable[] parameters)
        {
            var calls = new List<Expr.Call>();
            while (body is Expr.Call call && TryResolveOrdinaryCallTarget(call, out _))
            {
                calls.Add(call);
                if (MatchesVariables(call.Arguments, parameters))
                {
                    calls.Reverse();

                    return calls.ToArray();
                }

                if (call.Arguments is not [Expr.Call nested])
                {
                    return null;
                }

                body = nested;
            }

            return null;
        }

        private FormatColumn? ReadFormatColumn(Clause row, Erlang.Pattern.Tuple tuple)
        {
            if (tuple.Items is not [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable first, ..]
                || tuple.Items.Count > 3 || tuple.Items.Skip(1).Concat(row.Patterns.Skip(1)).Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(tuple.Items.Skip(1).Concat(row.Patterns.Skip(1)).Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return null;
            }

            var parameters = new[] { first }.Concat(row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()).ToArray();
            int arity = tuple.Items.Count;
            if (row.Body is Expr.Call forward && TryResolveOrdinaryCallTarget(forward, out _)
                && MatchesVariables(forward.Arguments, tuple.Items.Skip(1).Concat(row.Patterns.Skip(1)).Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return new(
                    arity,
                    key,
                    false,
                    arity == 3,
                    (left, right, _) =>
                {
                    if (arity == 3)
                    {
                        if (parameters.Length == 2)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                1,
                                XRegisterTag,
                                2
                            );
                        }

                        owner.MoveRegister(
                            XRegisterTag,
                            right,
                            XRegisterTag,
                            1
                        );
                    }

                    LoadFirst(left);
                    EmitPreparedTail(forward, location);
                }
                );
            }

            if (arity == 2 && row.Body is Expr.Call { Arguments: [Expr.Call producer, var suffix] } final
                && TryResolveOrdinaryCallTarget(final, out _) && MatchesVariables(producer.Arguments, parameters)
                && TryResolveOrdinaryCallTarget(producer, out _) && TryFoldSourceConstant(suffix, out Term argument))
            {
                return new(
                    arity,
                    key,
                    false,
                    false,
                    (left, _, live) =>
                {
                    EmitFrameAllocation(live, 0);
                    LoadFirst(left);
                    var at = EmitBranchCall(producer, location);
                    owner.EmitConstant(argument, 1);
                    EmitBranchTail(final, 0, at);
                }
                );
            }

            Expr expression = row.Body;
            Term[]? before = null;
            Term? longPrefix = null;
            if (ReadFormattingAppend(expression, out var prefix, out var rest) && TryFoldSourceConstant(prefix, out var literal)
                && literal is Cons)
            {
                before = ReadSmallFormatPrefix(prefix);
                longPrefix = before is null ? literal : null;
                expression = rest;
            }

            bool split = ReadFormattingAppend(expression, out var start, out var end);
            if (ReadFormattingCalls(start, parameters) is not { } calls)
            {
                return null;
            }

            if (arity == 2 && split && before is null && longPrefix is null && TryFoldSourceConstant(end, out var tail))
            {
                return new(
                    arity,
                    key,
                    false,
                    false,
                    (left, _, live) =>
                {
                    Prepare(left, live, 0);
                    owner.EmitConstant(tail, 1);
                    EmitAppendTail(0);
                }
                );
            }

            if (arity == 2 && !split && (before is not null || longPrefix is not null))
            {
                return new(
                    arity,
                    key,
                    false,
                    false,
                    (left, _, live) =>
                {
                    Prepare(left, live, 0);
                    if (before is not null)
                    {
                        EmitSmallFormatPrefix(before);
                        owner.EmitFrameReturn(0);
                    }
                    else
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                        owner.EmitConstant(longPrefix!, 0);
                        EmitAppendTail(0);
                    }
                }
                );
            }

            if (arity != 3 || !split || longPrefix is not null
                || !ReadFormattingAppend(end, out var delimiter, out var rightSide)
                || ReadSmallFormatPrefix(delimiter) is not { } separator
                || rightSide is not Expr.Call rightCall || !TryResolveOrdinaryCallTarget(rightCall, out _)
                || !MatchesVariables(rightCall.Arguments, (Erlang.Pattern.Variable)tuple.Items[2]))
            {
                return null;
            }

            return new(
                arity,
                key,
                false,
                true,
                (left, right, live) =>
            {
                EmitFrameAllocation(live, 1);
                SaveOutgoingX(right, 0);
                var at = Prepare(left, live, 1);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCall(rightCall, at);
                EmitAppendPrefixInX1(separator);
                ReloadOutgoingY(0, 0);
                if (before is null)
                {
                    EmitAppendTail(1);
                }
                else
                {
                    EmitRangeTrim(1, 0);
                    EmitAppend();
                    EmitSmallFormatPrefix(before);
                    owner.EmitFrameReturn(0);
                }
            }
            );

            void LoadFirst(int left)
            {
                if (left == 0)
                {
                    owner.EmitTuplePart(0, 1, 0);
                }
                else
                {
                    owner.MoveToX0(XRegisterTag, left);
                }
            }

            BeamSourceLocation Prepare(int left, int live, int slots)
            {
                if (slots == 0)
                {
                    EmitFrameAllocation(live, 0);
                }

                LoadFirst(left);
                var at = location;
                foreach (Expr.Call call in calls)
                {
                    at = EmitBranchCall(call, at);
                }

                return at;
            }
        }

        private bool TryEmitRecordFormatting(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable record], Body: var body }]
                || !DistinctBindings(input, record))
            {
                return false;
            }

            if (ReadFormattingAppend(body, out var left, out var right)
                && ReadFormattingCalls(left, input) is { } calls
                && right is Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable source } field] } convert
                && source.Name == record.Name && TryResolveOrdinaryCallTarget(convert, out _))
            {
                int failed = Label();
                EmitFrameAllocation(2, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 1);
                var at = location;
                foreach (var call in calls)
                {
                    at = EmitBranchCall(call, at);
                }

                SaveOutgoingX(0, 0);
                owner.EmitRecordTest(
                    failed,
                    YRegisterTag,
                    1,
                    Term.A(field.Name),
                    field.Arity
                );
                owner.EmitTuplePart(
                    1,
                    field.Index,
                    0,
                    YRegisterTag
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                EmitBranchCall(convert, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitAppendTail(1);
                Mark(failed);
                if (field.SourceLine != 0 && new BeamSourceLocation(field.PreprocessorFile ?? location.File, field.SourceLine) != at)
                {
                    owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
                }

                owner.Op(BadRecord, YRegisterTag, 1);

                return true;
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Apply
                    {
                        Function: Expr.RecordAccess { Value: Expr.Variable ownerName } selector, Arguments: [Expr.Variable item]
                    } apply,
                    Clauses: [
                    { Guard: null, Patterns: [var nil], Body: var empty },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: var found }]
                }
                || ownerName.Name != record.Name || item.Name != input.Name || ReadClosedListPattern(nil) is not Nil
                || !DistinctBindings(input, record, value))
            {
                return false;
            }

            Action<BeamSourceLocation> emitEmpty;
            Action<BeamSourceLocation>? emitFound = null;
            if (found is Expr.Variable returned && value.Name == returned.Name
                && empty is Expr.Call
                {
                    Arguments: [Expr.RecordAccess { Value: Expr.Variable root } baseField,
                        Expr.Call { Arguments: [var argument, var suffix] } inner]
                } outer
                && root.Name == record.Name && baseField.Name == selector.Name && baseField.Arity == selector.Arity
                && TryResolveOrdinaryCallTarget(outer, out _) && TryResolveOrdinaryCallTarget(inner, out _)
                && ReadFormattingCalls(argument, input) is { } stages && TryFoldSourceConstant(suffix, out var tail))
            {
                emitEmpty = at =>
                {
                    owner.Op(GetTupleElement, YRegisterTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, baseField.Index);
                    owner.Operand(YRegisterTag, 0);
                    ReloadOutgoingY(1, 0);
                    EmitFrameInitialization(1, 2);
                    foreach (var stage in stages)
                    {
                        at = EmitBranchCall(stage, at);
                    }

                    owner.EmitConstant(tail, 1);
                    at = EmitBranchCall(inner, at);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    EmitBranchTail(outer, 2, at);
                };
            }
            else if (empty is Expr.Sequence
            {
                Items: [Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result, Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Call producer,
                        Right: Expr.RecordAccess { Value: Expr.Variable origin } post
                    }
                }, Expr.Call consume]
            }
                && DistinctBindings(input, record, result) && MatchesVariables(producer.Arguments, input)
                && MatchesVariables(consume.Arguments, result) && TryResolveOrdinaryCallTarget(producer, out _)
                && TryResolveOrdinaryCallTarget(consume, out _) && origin.Name == record.Name
                && post.Name == selector.Name && post.Arity == selector.Arity
                && found is Expr.Call { Arguments: [Expr.Variable existing, Expr.Call fallback] } final
                && existing.Name == value.Name && MatchesVariables(fallback.Arguments, input, record)
                && TryResolveOrdinaryCallTarget(fallback, out _) && TryResolveOrdinaryCallTarget(final, out _))
            {
                emitEmpty = at =>
                {
                    ReloadOutgoingY(2, 0);
                    EmitFrameInitialization(2, 3);
                    EmitRangeTrim(1, 2);
                    at = EmitBranchCall(producer, at);
                    owner.EmitTuplePart(
                        0,
                        post.Index,
                        1,
                        YRegisterTag
                    );
                    EmitRangeTrim(2, 0);
                    EmitAppend();
                    EmitBranchTail(consume, 0, at);
                };
                emitFound = at =>
                {
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(2, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        2
                    );
                    EmitRangeTrim(2, 1);
                    at = EmitBranchCall(fallback, at);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    EmitBranchTail(final, 1, at);
                };
            }
            else
            {
                return false;
            }

            int other = Label();
            int bad = Label();
            int offset = emitFound is null ? 0 : 1;
            int slots = 2 + offset;
            EmitDetailRecordTest(
                1,
                selector.Arity,
                Term.A(selector.Name),
                bad
            );
            EmitFrameAllocation(2, slots);
            EmitFrameInitialization(0, offset);
            SaveOutgoingX(1, offset);
            SaveOutgoingX(0, offset + 1);
            owner.EmitTuplePart(1, selector.Index, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(offset + 1, 0);
            EmitFunctionValueCallOpcode(apply);
            if (emitFound is not null)
            {
                SaveOutgoingX(0, 0);
            }

            var previous = apply.SourceLine == 0 ? location : new BeamSourceLocation(location.File, apply.SourceLine);
            EmitProjectionTest(IsNil, 0, other);
            emitEmpty(previous);
            Mark(other);
            if (emitFound is null)
            {
                owner.EmitFrameReturn(slots);
            }
            else
            {
                emitFound(previous);
            }

            Mark(bad);
            owner.EmitLine(new(selector.PreprocessorFile ?? location.File, selector.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }
    }
}
