using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorBranch(int Labels, Action<int, int> Emit);
        private sealed record CursorRange(long Lower, long Upper);

        private bool TryEmitCursorColumns(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Arity != 1 || owner.IsDeclaredNative((function.Name, 1))
                || function.Clauses is not
                [
                { Patterns: [var nil], Guard: null, Body: var emptyResult },
                    ..,
                { Patterns: [Erlang.Pattern.Variable other], Guard: null, Body: var fallback }
                ] || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(emptyResult, out var empty)
                || !TryFoldSourceConstant(fallback, out var rejected))
                return false;

            var columns = new List<CursorBranch>();
            bool reduced = false;
            int index = 1;
            int end = function.Clauses.Count - 1;
            while (index < end)
            {
                var row = function.Clauses[index];
                if (row.Guard is null)
                {
                    if (ReadCursorLiterals(function.Clauses, ref index, null) is not { } literals)
                        return false;

                    columns.Add(literals);
                }
                else if (row.Patterns[0] is AliasPattern)
                {
                    if (reduced || index + 2 >= end || ReadCursorRanges(row, function.Clauses[index + 1]) is not { } ranges)
                        return false;

                    index += 2;
                    if (ReadCursorLiterals(function.Clauses, ref index, ranges.Upper) is not { } lower || index >= end)
                        return false;

                    reduced = true;
                    columns.Add(new(ranges.Branch.Labels, (first, next) =>
                        ranges.Branch.Emit(first, next + lower.Labels + 1)));
                    columns.Add(lower);
                }
                else
                {
                    if (ReadCursorGuard(row) is not { } guarded)
                        return false;

                    columns.Add(guarded);
                    index++;
                }
            }

            if (columns.Count == 0 || function.Clauses[1].Guard is not null)
                return false;

            // Each block owns its internal labels and the next block starts at
            // the following label. Fallthrough from the last head skips the nil test.
            int start = owner.nextLabel - 1;
            int done = start + columns.Sum(c => c.Labels + 1);
            int issue = done + 1;
            owner.nextLabel = issue + 1;
            EmitProjectList(
                0,
                1,
                2,
                done
            );
            for (int column = 0; column < columns.Count; column++)
            {
                if (column != 0)
                    Mark(start);

                var branch = columns[column];
                int following = start + branch.Labels + 1;
                branch.Emit(start, following == done ? issue : following);
                start = following;
            }

            Mark(done);
            EmitProjectionTest(IsNil, 0, issue);
            owner.EmitConstant(empty, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(issue);
            owner.EmitConstant(rejected, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private CursorBranch? ReadCursorLiterals(IReadOnlyList<Clause> rows, ref int index, long? upper)
        {
            var choices = new SortedDictionary<long, CursorBranch>();
            while (index + 1 < rows.Count && rows[index].Guard is null)
            {
                if (rows[index] is not
                    {
                        Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Literal { Value: Integer first }, ..],
                            Tail: Erlang.Pattern.Variable tail
                        } prefix],
                        Body: var action
                    }
                    || first.Value < long.MinValue || first.Value > long.MaxValue || IsWildcard(tail)
                    || upper.HasValue && first.Value >= upper.Value || prefix.Items.Any(p => p is not Erlang.Pattern.Literal))
                    return null;

                CursorBranch? arm = prefix.Items.Count > 1
                    ? ReadCursorPrefixSuffix(
                        prefix,
                        tail,
                        action,
                        upper.HasValue
                    )
                    : ReadCursorPrefixEffect(tail, action);
                if (arm is null || !choices.TryAdd((long)first.Value, arm))
                    return null;

                index++;
            }

            if (choices.Count < 2)
                return null;

            return new(
                choices.Values.Sum(arm => arm.Labels + 1),
                (start, failure) =>
            {
                var labels = new Dictionary<long, int>();
                int cursor = start;
                foreach (var (key, arm) in choices.Reverse())
                {
                    labels[key] = ++cursor;
                    cursor += arm.Labels;
                }

                owner.instructions.WriteByte(SelectValue);
                if (upper.HasValue)
                    owner.EmitTypedRegister(1, NumberTypeBits, upper: upper.Value);
                else
                    owner.Operand(XRegisterTag, 1);

                owner.EmitMembershipSelectTable(failure, choices.Keys.Select(k => ((Term)Term.I(k), labels[k])).ToArray());
                foreach (var (key, arm) in choices.Reverse())
                {
                    Mark(labels[key]);
                    arm.Emit(labels[key], failure);
                }
            }
            );
        }

        private CursorBranch? ReadCursorPrefixSuffix(
            Erlang.Pattern.List prefix,
            Erlang.Pattern.Variable tail,
            Expr action,
            bool reuseInput
        )
        {
            if (action is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable forwarded] } || forwarded.Name != tail.Name)
                return null;

            return new(
                0,
                (_, failure) =>
            {
                int head = reuseInput ? 0 : 3;
                int rest = reuseInput ? 3 : 4;
                int source = 2;
                foreach (var field in prefix.Items.Skip(1).Cast<Erlang.Pattern.Literal>())
                {
                    EmitProjectList(
                        source,
                        head,
                        rest,
                        failure
                    );
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, head);
                    owner.LiteralOperand(field.Value);
                    source = rest;
                }

                EmitOwnedRecordHeap(3, rest + 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, rest);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }
            );
        }

        private CursorBranch? ReadCursorGuard(Clause row)
        {
            if (row.Patterns is not [Erlang.Pattern.List
                { Items: [Erlang.Pattern.Variable value], Tail: Erlang.Pattern.Variable tail }]
                || !DistinctBindings(value, tail) || ReadNumericGuardChoices(row.Guard, value) is not { } choices)
                return null;

            Action body;
            if (row.Body is Expr.Call call && MatchesVariables(call.Arguments, tail) && TryResolveOrdinaryCallTarget(call, out _))
                body = () =>
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        0
                    );
                    EmitPreparedTail(call, location);
                };
            else if (row.Body is Expr.Tuple { Items: [var item, Expr.Variable output] } && output.Name == tail.Name)
            {
                if (item is Expr.Literal { Value: Atom tag })
                    body = () =>
                    {
                        EmitOwnedRecordHeap(3, 3);
                        EmitWrappingPair(tag, 2);
                        owner.instructions.WriteByte(BeamEmissionFormat.Return);
                    };
                else if (item is Expr.Call { Function: AutoImportNames.ListToAtom, Arguments: [Expr.List { Tail: null } singleton] } convert
                    && owner.ResolvesErlangBif(convert) && MatchesVariables(singleton.Items, value))
                    body = () =>
                    {
                        EmitFrameAllocation(3, 1, 2);
                        SaveOutgoingX(2, 0);
                        EmitFormatCons(
                            XRegisterTag,
                            1,
                            null,
                            0,
                            0
                        );
                        EmitBranchCall(convert, location);
                        EmitCursorPairReturn();
                    };
                else
                    return null;
            }
            else
                return null;

            return new(1, (start, failure) =>
            {
                EmitNumericGuardChoices(
                    1,
                    0,
                    choices,
                    start + 1,
                    failure
                );
                body();
            });
        }

        private void EmitCursorPairReturn()
        {
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }

        // A failed lower bound excludes all non-numeric Erlang terms.
        // On the high side of the first interval two disjoint alternatives
        // share an action. A later literal column can only match on the low side.
        private (CursorBranch Branch, long Upper)? ReadCursorRanges(Clause first, Clause second)
        {
            var a = ReadRangeRow(first);
            var b = ReadRangeRow(second);
            if (a is not { Ranges: [var low] } || b is not { Ranges: [var high, var middle] }
                || low.Upper >= middle.Lower || middle.Upper >= high.Lower)
                return null;

            var left = a.Value.Branch;
            var right = b.Value.Branch;
            var plan = new CursorBranch(
                left.Labels + right.Labels + 3,
                (start, failed) =>
            {
                int upper = start + left.Labels + 1;
                int next = upper + 1;
                int matched = upper + 2;
                int small = matched + right.Labels + 1;
                owner.Op(IsGreaterOrEqual, LabelTag, small);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(Term.I(low.Lower));
                owner.Op(IsGreaterOrEqual, LabelTag, upper);
                owner.LiteralOperand(Term.I(low.Upper));
                owner.EmitTypedRegister(1, AnyTypeBits, lower: low.Lower);
                left.Emit(start, failed);
                Mark(upper);
                owner.Op(IsGreaterOrEqual, LabelTag, next);
                owner.EmitTypedRegister(1, AnyTypeBits, lower: low.Upper);
                owner.LiteralOperand(Term.I(high.Lower));
                owner.Op(IsGreaterOrEqual, LabelTag, failed);
                owner.LiteralOperand(Term.I(high.Upper));
                owner.EmitTypedRegister(1, AnyTypeBits, lower: high.Lower);
                JumpTo(matched);
                Mark(next);
                owner.Op(IsGreaterOrEqual, LabelTag, small);
                owner.EmitTypedRegister(
                    1,
                    NumberTypeBits,
                    low.Upper,
                    high.Lower
                );
                owner.LiteralOperand(Term.I(middle.Lower));
                owner.Op(IsGreaterOrEqual, LabelTag, failed);
                owner.LiteralOperand(Term.I(middle.Upper));
                owner.EmitTypedRegister(
                    1,
                    NumberTypeBits,
                    middle.Lower,
                    high.Lower
                );
                Mark(matched);
                right.Emit(matched, failed);
            }
            );

            return (plan, middle.Lower);
        }

        private (CursorRange[] Ranges, CursorBranch Branch)? ReadRangeRow(Clause row)
        {
            if (row.Patterns is not [AliasPattern alias] || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }
                || !IsWildcard(tail) || !DistinctBindings(head, whole) || row.Guard is null
                || row.Body is not Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable taken, Erlang.Pattern.Variable rest] },
                        Value: Expr.Call { Arguments: [Expr.FunctionReference predicate, Expr.Variable input] } split
                    }, ..]
                } sequence
                || !DistinctBindings(
                    head,
                    whole,
                    taken,
                    rest
                ) || input.Name != whole.Name || PrefixResultType(split) == 0
                || !entries.TryGetValue((predicate.Name, predicate.Arity), out int target))
                return null;

            var limits = new List<CursorRange>();
            IReadOnlyList<Expr> alternatives = row.Guard is Expr.GuardAlternatives guard ? guard.Items : [row.Guard];
            foreach (var test in alternatives)
            {
                if (test is not Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Literal { Value: Integer a }, Right: Expr.Variable low },
                        Right: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable high, Right: Expr.Literal { Value: Integer b } }
                    }
                    || low.Name != head.Name || high.Name != head.Name || a.Value > b.Value
                    || a.Value < long.MinValue || b.Value > long.MaxValue)
                    return null;

                limits.Add(new((long)a.Value, (long)b.Value));
            }

            if (sequence.Items is [_, Expr.Tuple { Items: [Expr.Call convert, Expr.Variable forwarded] }]
                && MatchesVariables(convert.Arguments, taken) && forwarded.Name == rest.Name && TryResolveOrdinaryCallTarget(convert, out _))
            {
                return (limits.ToArray(), new CursorBranch(
                    0,
                    (_, _) =>
                {
                    var site = Split(1);
                    owner.EmitTuplePart(0, 0, 1);
                    SaveRequestField(0, 1, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        0
                    );
                    EmitBranchCall(convert, site);
                    EmitCursorPairReturn();
                }
                ));
            }

            if (sequence.Items is not
                [
                    _,
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable bound,
                    Value: Expr.Try
                    {
                        After: null, Clauses: [],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call parse] },
                        Catches: [
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, var reason, var trace] }],
                                Body: Expr.Call recover
                            }]
                    }
                },
                    Expr.Tuple output
                ] || !DistinctBindings(
                    head,
                    whole,
                    taken,
                    rest,
                    bound
                ) || !MatchesVariables(output.Items, bound, rest)
                || !IsWildcard(reason) || !IsWildcard(trace) || !MatchesVariables(parse.Arguments, taken)
                || !MatchesVariables(recover.Arguments, taken) || !TryResolveOrdinaryCallTarget(parse, out _)
                || !TryResolveOrdinaryCallTarget(recover, out _))
                return null;

            return (limits.ToArray(), new CursorBranch(
                2,
                (start, _) =>
            {
                var site = Split(3);
                SaveRequestField(0, 0, 1);
                SaveRequestField(0, 1, 0);
                owner.Op(TryEnter, YRegisterTag, 2);
                owner.Operand(LabelTag, start + 1);
                ReloadOutgoingY(1, 0);
                site = EmitBranchCall(parse, site);
                owner.Op(TryEnd, YRegisterTag, 2);
                EmitOwnedRecordHeap(6, 1);
                EmitWrappingPair(tag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(3);
                Mark(start + 1);
                owner.Op(TryCase, YRegisterTag, 2);
                owner.EmitAtomTest(
                    0,
                    kind.Name,
                    start + 2,
                    AtomTypeBits
                );
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 1);
                EmitBranchCall(recover, site);
                EmitCursorPairReturn();
                Mark(start + 2);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            }
            ));

            BeamSourceLocation Split(int slots)
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, slots);
                owner.EmitClosureHeap(0, 1, 1);
                EmitFrameInitialization(0, slots);
                owner.EmitDeclaredFunctionReference(predicate, target, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);

                return EmitBranchCall(split, location);
            }
        }

        private CursorBranch? ReadCursorPrefixEffect(Erlang.Pattern.Variable tail, Expr action)
        {
            if (action is Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Fun { SelfName: null } closure, Expr.Variable input] } drop] } recur
                && input.Name == tail.Name && HasClosureInputs(closure, [tail])
                && TryResolveOrdinaryCallTarget(drop, out _) && TryResolveOrdinaryCallTarget(recur, out _))
            {
                return new(0, (_, _) =>
                {
                    var at = EmitCursorClosureCall(closure, drop);
                    EmitProtectedProjectionTail(recur, 0, at);
                });
            }

            if (action is Expr.Case selection)
                return ReadDelimitedCursor(tail, selection);

            if (action is not Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable rest] },
                        Value: Expr.Call { Arguments: [Expr.FunctionReference reference, Expr.Variable list] } split
                    },
                        Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } convert,
                        Clauses: [.., { Guard: null, Patterns: [Erlang.Pattern.Variable key], Body: Expr.Tuple output }]
                    } branch
                    ]
                }
                || !DistinctBindings(
                    tail,
                    prefix,
                    rest,
                    key
                ) || list.Name != tail.Name || PrefixResultType(split) == 0
                || !entries.TryGetValue((reference.Name, reference.Arity), out int target)
                || !MatchesVariables(convert.Arguments, prefix) || !MatchesVariables(output.Items, key, rest)
                || !localFunctions.TryGetValue((convert.Function, 1), out var definition)
                || owner.IsDeclaredNative((convert.Function, 1)) || definition.IsInlineFailure
                || !definition.Clauses.All(c => c.Body is Expr.Literal { Value: Atom }
                    || c.Body is Expr.Call { Function: AutoImportNames.ListToAtom, Arguments.Count: 1 } atom && owner.ResolvesErlangBif(atom)))
                return null;

            var cases = new SortedDictionary<Atom, Term>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in branch.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom label }] }
                    || !TryFoldSourceConstant(row.Body, out var result) || !cases.TryAdd(label, result))
                    return null;
            }

            if (cases.Count < 2)
                return null;

            return new(
                cases.Count + 1,
                (start, _) =>
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
                owner.EmitClosureHeap(0, 3, 1);
                EmitFrameInitialization(0, 1);
                owner.EmitDeclaredFunctionReference(reference, target, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                var at = EmitBranchCall(split, location);
                owner.EmitTuplePart(0, 0, 1);
                SaveRequestField(0, 1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                EmitBranchCall(convert, at);
                int fallback = start + cases.Count + 1;
                EmitAtomMatrixSelection(
                    0,
                    fallback,
                    cases.Keys.Select((atom, i) => (atom, fallback - i - 1)),
                    AtomTypeBits
                );
                int next = start;
                foreach (var result in cases.Values.Reverse())
                {
                    Mark(++next);
                    owner.EmitConstant(result, 0);
                    owner.EmitFrameReturn(1);
                }

                Mark(fallback);
                EmitCursorPairReturn();
            }
            );
        }

        private BeamSourceLocation EmitCursorClosureCall(Expr.Fun closure, Expr.Call call)
        {
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(0, 3, 1);
            EmitGeneralClosure(closure, heapChecked: true);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );

            return EmitBranchCall(call, location);
        }

        private CursorBranch? ReadDelimitedCursor(Erlang.Pattern.Variable tail, Expr.Case selection)
        {
            if (selection is not
                {
                    Value: Expr.Call { Arguments: [Expr.Fun { SelfName: null } closure, Expr.Variable value] } read,
                    Clauses:
                    [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [AliasPattern alias, Erlang.Pattern.List
                            { Items: [Erlang.Pattern.Literal delimiter], Tail: Erlang.Pattern.Variable remaining }]
                        }],
                        Body: Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable word] }, Expr.Variable suffix] }
                    },
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [var nil, Erlang.Pattern.List
                            { Items: [Erlang.Pattern.Literal close], Tail: Erlang.Pattern.Variable ignored }]
                        }],
                        Body: var shortResult
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable otherwise], Body: var failure }
                    ]
                }
                || value.Name != tail.Name || !HasClosureInputs(closure, [tail]) || PrefixResultType(read) != ProperListTypeBits
                || !TryReadPatternAlias(alias, out var bound, out var shape)
                || shape is not Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable rest }
                || !IsWildcard(head) || !IsWildcard(rest) || !DistinctBindings(tail, bound, remaining)
                || word.Name != bound.Name || suffix.Name != remaining.Name || !IsWildcard(ignored) || !IsWildcard(otherwise)
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(shortResult, out var empty)
                || !TryFoldSourceConstant(failure, out var error))
                return null;

            return new(
                2,
                (start, _) =>
            {
                EmitCursorClosureCall(closure, read);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitProjectionTest(IsNonemptyList, 1, start + 1);
                EmitProjectList(
                    0,
                    2,
                    0,
                    start + 2
                );
                owner.Op(ExactEqualTest, LabelTag, start + 2);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(delimiter.Value);
                EmitOwnedRecordHeap(6, 2);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
                Mark(start + 1);
                EmitProjectionTest(IsNonemptyList, 0, start + 2);
                owner.Op(GetHead, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(ExactEqualTest, LabelTag, start + 2);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(close.Value);
                owner.EmitConstant(empty, 0);
                owner.EmitFrameReturn(0);
                Mark(start + 2);
                owner.EmitConstant(error, 0);
                owner.EmitFrameReturn(0);
            }
            );
        }
    }
}
