using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool PlanContextLiterals(
            ContextCursorRow[] rows,
            ContextTransitions transitions,
            CursorBlock entry,
            CursorFlow flow
        )
        {
            var cases = new Dictionary<int, (Term Tag, Expr.Call Resume, CursorBlock Exit)>();
            var longest = rows[0].Prefix;
            int prior = longest.Length + 1;
            foreach (var row in rows)
            {
                int length = row.Prefix.Length;
                if (row.Head is not null || row.Guard is not null || row.Body is not Expr.Call resume
                    || length >= prior || !longest.Take(length).SequenceEqual(row.Prefix)
                    || row.AddedItem(resume, row.Tail) is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable line] }
                    || line.Name != row.Context.Name || !transitions.Track(resume))
                {
                    return false;
                }
                prior = length;
                cases.Add(length, (tag.Value, resume, new CursorBlock { Incoming = true }));
            }
            if (prior != 1 || cases.Count > 3)
            {
                return false;
            }
            // Until another prefix succeeds, keep its suffix available on the
            // failure edge. A successful second prefix releases X1 for reuse.
            var lengths = cases.Keys.Order().ToArray();
            entry.Emit = () =>
            {
                int cursor = 1;
                int depth = 1;
                for (int i = 1; i < lengths.Length; i++)
                {
                    int reject = cases[lengths[i - 1]].Exit.Label;
                    int scratch = i == 1 ? 4 : 1;
                    int temp = i == 1 ? 5 : 4;
                    while (depth < lengths[i])
                    {
                        owner.EmitNonemptyList(cursor, reject);
                        owner.EmitListParts(
                            cursor,
                            XRegisterTag,
                            scratch,
                            XRegisterTag,
                            temp
                        );
                        owner.Op(ExactEqualTest, LabelTag, reject);
                        owner.Operand(XRegisterTag, scratch);
                        owner.LiteralOperand(longest[depth++]);
                        cursor = temp;
                    }
                }
                Finish(longest.Length, cursor);
            };
            for (int i = lengths.Length - 2; i >= 0; --i)
            {
                int length = lengths[i];
                var exit = cases[length].Exit;
                exit.Emit = () => Finish(length, length == 1 ? 1 : 5);
                flow.Place(exit);
            }

            return true;

            void Finish(int length, int cursor)
            {
                var arm = cases[length];
                int temp = cursor == 1 ? 4 : 1;
                EmitOwnedRecordHeap(3 + ConsHeapWords, Math.Max(4, cursor + 1));
                owner.EmitTupleHeader(XRegisterTag, 2, temp);
                owner.LiteralOperand(arm.Tag);
                owner.Operand(XRegisterTag, 2);
                owner.Op(PutList, XRegisterTag, temp);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 3);
                if (cursor != 1)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        cursor,
                        XRegisterTag,
                        1
                    );
                }
                EmitPreparedTail(arm.Resume, location);
            }
        }

        private Action? ReadContextCollector(ContextCursorRow row, ContextTransitions transitions)
        {
            if (row.Head is not null || row.Prefix.Length != 1 || row.Guard is not null
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable rest] },
                        Value: Expr.Call { Arguments: [Expr.Variable from, Expr.Variable line, ..] } collect
                    }, Expr.Call resume]
                }
                || !row.CanBind(item, rest) || !transitions.Track(resume) || !TryResolveOrdinaryCallTarget(collect, out _)
                || !ProvesCursorResult(collect, [], 2) || row.AddedItem(resume, rest) is not Expr.Variable value || value.Name != item.Name
                || from.Name != row.Tail.Name || line.Name != row.Context.Name || collect.Arguments.Count >= FirstReservedXRegister)
            {
                return null;
            }
            var arguments = new List<Term>();
            foreach (var argument in collect.Arguments.Skip(2))
            {
                if (!TryFoldSourceConstant(argument, out var seed))
                {
                    return null;
                }
                arguments.Add(seed);
            }

            return () =>
            {
                EmitContextFrame(3, 4, cons: false);
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                for (int i = arguments.Count - 1; i >= 0; --i)
                {
                    owner.EmitConstant(arguments[i], i + 2);
                }
                var at = EmitBranchCall(collect, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.EmitTuplePart(0, 0, 1);
                EmitContextCons(1, 0);
                owner.EmitTuplePart(0, 1, 1);
                EmitContextResume(resume, 3, at);
            };
        }

        private Action? ReadContextSkip(ContextCursorRow row, ContextTransitions transitions, HashSet<Expr.Call> updates)
        {
            if (row.Guard is not null || row.Head is not null || row.Prefix.Length != 2)
            {
                return null;
            }
            if (row.Body is Expr.Call { Arguments: [Expr.Variable first, Expr.Call skip, Expr.Variable third, Expr.Variable fourth] } direct
                && first.Name == row.Owner.Name && third.Name == row.Context.Name && fourth.Name == row.Accumulator.Name
                && MatchesVariables(skip.Arguments, row.Tail) && TryResolveOrdinaryCallTarget(skip, out _) && transitions.Track(direct))
            {
                return () =>
                {
                    EmitContextFrame(3, 7, cons: false);
                    owner.MoveToX0(XRegisterTag, 6);
                    var at = EmitBranchCall(skip, location);
                    ReloadOutgoingY(1, 2);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 3);
                    ReloadOutgoingY(2, 0);
                    EmitRetiredBranch(direct, 3, at);
                };
            }
            if (row.Body is not Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable rest]
                        }, Value: Expr.Call { Arguments: [_, _, _, var initial] } read
                    },
                    Expr.Call resume]
                } || !row.CanBind(context, rest)
                || !MatchesVariables(
                    read.Arguments.Take(3).ToArray(),
                    row.Owner,
                    row.Tail,
                    row.Context
                )
                || !MatchesVariables(
                    resume.Arguments,
                    row.Owner,
                    rest,
                    context,
                    row.Accumulator
                )
                || !TryFoldSourceConstant(initial, out var seed) || !ReturnsCursorContext(read) || !transitions.Track(resume))
            {
                return null;
            }

            updates.Add(read);

            return () =>
            {
                EmitFrameAllocation(7, 2);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(0, 1);
                owner.EmitConstant(seed, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    6,
                    XRegisterTag,
                    1
                );
                var at = EmitBranchCall(read, location);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitTuplePart(0, 1, 1);
                ReloadOutgoingY(0, 3);
                ReloadOutgoingY(1, 0);
                EmitRetiredBranch(resume, 2, at);
            };
        }

        private void EmitContextBounds(
            int input,
            (long Low, long High) bounds,
            int below,
            int above,
            long? prior = null
        )
        {
            owner.Op(IsGreaterOrEqual, LabelTag, below);
            if (prior.HasValue)
            {
                owner.EmitTypedRegister(input, AnyTypeBits, lower: prior);
            }
            else
            {
                owner.Operand(XRegisterTag, input);
            }
            owner.LiteralOperand(new Integer(bounds.Low));
            owner.Op(IsGreaterOrEqual, LabelTag, above);
            owner.LiteralOperand(new Integer(bounds.High));
            owner.EmitTypedRegister(input, AnyTypeBits, lower: bounds.Low);
        }

        private bool PlanContextPrefix(
            ContextCursorRow[] rows,
            ContextTransitions transitions,
            CursorBlock entry,
            CursorFlow flow,
            CursorBlock reject,
            HashSet<Expr.Call> updates
        )
        {
            if (rows.All(row => row.Head is null && row.Body is Expr.Call { Arguments: [_, Expr.Variable, _, Expr.List] }))
            {
                return PlanContextLiterals(
                    rows,
                    transitions,
                    entry,
                    flow
                );
            }
            if (rows.Length == 1 && rows[0].Prefix.Length == 1 && rows[0].Head is null)
            {
                entry.Emit = ReadContextCollector(rows[0], transitions);

                return entry.Emit is not null;
            }
            int offset = rows[0].Head is null ? 1 : 0;
            var skip = offset == 1 ? ReadContextSkip(rows[0], transitions, updates) : null;
            if (offset == 1 && skip is null)
            {
                return false;
            }
            var tests = new List<((long Low, long High) Range, Action Action)>();
            foreach (var row in rows.Skip(offset))
            {
                if (row.Prefix.Length != 1 || row.Bounds is not { } bounds || tests.Count != 0 && tests[^1].Range.High >= bounds.Low
                    || ReadContextRangeAction(row, transitions) is not { } action)
                {
                    return false;
                }
                tests.Add((bounds, action));
            }
            var blocks = tests.Select((_, index) => index + offset == 0 ? entry : new CursorBlock { Incoming = true }).ToArray();
            entry.Emit = () =>
            {
                owner.EmitNonemptyList(1, reject.Label);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    6
                );
                if (skip is not null)
                {
                    owner.Op(ExactEqualTest, LabelTag, blocks.Length == 0 ? reject.Label : blocks[0].Label);
                    owner.Operand(XRegisterTag, 5);
                    owner.LiteralOperand(rows[0].Prefix[1]);
                    skip();
                }
            };
            for (int i = 0; i < tests.Count; ++i)
            {
                int index = i;
                var block = blocks[i];
                var before = block.Emit;
                var above = i + 1 < tests.Count ? blocks[i + 1] : reject;
                if (block != entry)
                {
                    flow.Place(block);
                }
                block.Emit = () =>
                {
                    before?.Invoke();
                    var test = tests[index];
                    EmitContextBounds(
                        5,
                        test.Range,
                        reject.Label,
                        above.Label,
                        index == 0 ? null : tests[index - 1].Range.High
                    );
                    test.Action();
                };
            }

            return true;
        }

        private Action? ReadContextSingle(ContextCursorRow row, ContextTransitions transitions)
        {
            if (row.Head is null || row.Prefix.Length > 0 || row.Guard is not null || row.Body is not Expr.Call resume
                || !transitions.Track(resume) || row.AddedItem(resume, row.Tail) is not Expr.Tuple
                {
                    Items: [
                    Expr.Call { Arguments: [Expr.List { Tail: null, Items: [Expr.Variable value] }] } transform, Expr.Variable context]
                }
                || row.Head.Name != value.Name || row.Context.Name != context.Name || !TryResolveOrdinaryCallTarget(transform, out var module))
            {
                return null;
            }

            return () =>
            {
                EmitContextFrame(4, 5, preserveTail: true);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 4), null, 0);
                var at = EmitBranchCall(transform with { Module = module }, location);
                EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 2);
                EmitContextCons(0, 1);
                ReloadOutgoingY(0, 1);
                EmitContextResume(resume, 4, at);
            };
        }

        private bool TryEmitContextCursor(FunctionDefinition function, int failure) =>
            PlanContextCursor(function, failure) is { } plan && plan.Flow.Write(this);

        private long? ReadPlannedCursorFloor(FunctionDefinition caller, Expr.Call update)
        {
            var plan = PlanContextCursor(caller, 0);

            return plan is { } context && context.Updates.Contains(update) ? context.Floor : null;
        }

        private (CursorFlow Flow, long? Floor, HashSet<Expr.Call> Updates)? PlanContextCursor(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                    _, ..,
                {
                    Guard: null, Patterns: [var ignored, var empty, Erlang.Pattern.Variable counter,
                        Erlang.Pattern.Variable acc], Body: Expr.Tuple
                        {
                            Items: [
                            Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer step } } increment,
                            Expr.Variable result]
                        }
                }]
                || !DistinctBindings(counter, acc) || !IndependentVariables([ignored], counter, acc) || !IsEmptyListPattern(empty)
                || result.Name != acc.Name || value.Name != counter.Name || step.Value.Sign < 0)
            {
                return null;
            }
            var transitions = new ContextTransitions(function);
            var updates = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var groups = new Dictionary<Integer, List<ContextCursorRow>>();
            var general = new List<ContextCursorRow>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadContextCursorRow(clause) is not { } row)
                {
                    return null;
                }
                if (row.Prefix.Length == 0)
                {
                    general.Add(row);

                    continue;
                }
                if (general.Count != 0)
                {
                    return null;
                }
                var key = row.Prefix[0];
                if (!groups.TryGetValue(key, out var group))
                {
                    groups.Add(key, group = []);
                }
                group.Add(row);
            }
            if (groups.Count < 2 || general.Count < 4
                || general[^2] is not { Head: { } blank, Guard: { } guard, Body: Expr.Call skip } whitespace
                || ReadInclusiveListIntegerBound(guard, blank.Name, false) is not long limit
                || !MatchesVariables(
                    skip.Arguments,
                    whitespace.Owner,
                    whitespace.Tail,
                    whitespace.Context,
                    whitespace.Accumulator
                )
                || !transitions.Track(skip) || ReadContextSingle(general[^1], transitions) is not { } emitSingle
                || general[^3].Bounds is not { } low || limit >= low.Low
                || ReadContextRangeAction(general[^3], transitions) is not { } emitLow)
            {
                return null;
            }
            var flow = new CursorFlow();
            var ranges = general.Take(general.Count - 3).ToArray();
            var tests = ranges.Select(_ => new CursorBlock { Incoming = true }).ToArray();
            var lower = new CursorBlock { Incoming = true };
            var below = new CursorBlock { Incoming = true };
            var single = new CursorBlock(emitSingle) { Incoming = true };
            var done = new CursorBlock { Incoming = true };
            var blocks = groups.Keys.ToDictionary(key => key, _ => new CursorBlock { Incoming = true });
            flow.Place(new CursorBlock(() =>
            {
                owner.EmitNonemptyList(1, done.Label);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    1
                );
                owner.EmitMembershipSelect(4, tests[0].Label, blocks.OrderBy(item => item.Key.Value)
                    .Select(item => ((Term)item.Key, item.Value.Label)));
            }));
            foreach (var key in groups.Keys.OrderByDescending(key => key.Value))
            {
                flow.Place(blocks[key]);
                if (!PlanContextPrefix(
                    groups[key].ToArray(),
                    transitions,
                    blocks[key],
                    flow,
                    tests[0],
                    updates
                ))
                {
                    return null;
                }
            }

            long? previous = null;
            for (int i = 0; i < ranges.Length; ++i)
            {
                var row = ranges[i];
                if (row.Bounds is not { } range || range.Low <= (previous ?? low.High))
                {
                    return null;
                }
                var prior = previous;
                var next = i + 1 < ranges.Length ? tests[i + 1] : single;
                var test = tests[i];
                test.Emit = () => EmitContextBounds(
                    4,
                    range,
                    lower.Label,
                    next.Label,
                    prior
                );
                flow.Place(test);
                if (row.Body is Expr.Sequence { Items: [_, Expr.Case] })
                {
                    if (!PlanClassifiedContext(
                        row,
                        transitions,
                        test,
                        flow
                    ))
                    {
                        return null;
                    }
                }
                else if (ReadContextRangeAction(row, transitions) is { } emit)
                {
                    test.Emit += emit;
                }
                else
                {
                    return null;
                }
                previous = range.High;
            }

            long? upper = ranges[^1].Bounds?.Low;
            lower.Emit = () =>
            {
                owner.Op(IsGreaterOrEqual, LabelTag, below.Label);
                owner.EmitTypedRegister(4, NumberTypeBits, upper: upper);
                owner.LiteralOperand(new Integer(low.Low));
                owner.Op(IsGreaterOrEqual, LabelTag, single.Label);
                owner.LiteralOperand(new Integer(low.High));
                owner.EmitTypedRegister(
                    4,
                    NumberTypeBits,
                    low.Low,
                    upper
                );
                emitLow();
            };
            below.Emit = () =>
            {
                owner.Op(IsGreaterOrEqual, LabelTag, single.Label);
                owner.LiteralOperand(new Integer(limit));
                owner.EmitTypedRegister(4, NumberTypeBits, upper: low.Low);
                EmitPreparedTail(skip, location);
            };
            long? floor = ReadCursorContextFloor(function, transitions);
            done.Emit = () => EmitContextCursorEnd(
                failure,
                increment,
                step,
                floor
            );
            flow.Place(lower);
            flow.Place(below);
            flow.Place(single);
            flow.Place(done);

            return (flow, floor, updates);
        }
    }
}
