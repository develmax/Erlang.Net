using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PrefixTransfer(
            Integer? First,
            Integer? Second,
            int Accumulator,
            Integer?[] Prepend,
            int Counter,
            Expr.Binary? Step,
            Expr.Call Tail
        );

        private PrefixTransfer? ReadPrefixTransfer(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [var head, ..], Tail: Erlang.Pattern.Variable tail } list, ..],
                    Body: Expr.Call { Arguments: [Expr.Variable remainder, ..] } call
                }
                || !HasOrdinaryClosedTryTarget(call) || call.Arguments.Count != row.Patterns.Count
                || list.Items.Count > 2 || tail.Name != remainder.Name || IsWildcard(tail)
                || !IndependentVariables(row.Patterns.Skip(1), tail))
            {
                return null;
            }

            Erlang.Pattern.Variable? alias = null;
            if (head is AliasPattern binding)
            {
                if (!TryReadPatternAlias(binding, out alias, out head) || head is not Erlang.Pattern.Literal)
                {
                    return null;
                }
            }

            Integer? first = null;
            if (head is Erlang.Pattern.Literal { Value: Integer key })
            {
                first = key;
            }
            else if (head is Erlang.Pattern.Variable input)
            {
                alias = input;
            }
            else
            {
                return null;
            }

            if (alias is not null && (IsWildcard(alias) || !IndependentVariables(row.Patterns.Skip(1), tail, alias)))
            {
                return null;
            }

            Integer? second = null;
            if (list.Items.Count == 2)
            {
                if (first is null || list.Items[1] is not Erlang.Pattern.Literal { Value: Integer next })
                {
                    return null;
                }
                second = next;
            }

            var items = new List<Integer?>();
            Expr.Binary? step = null;
            int accumulator = -1;
            int counter = -1;
            for (int i = 1; i < row.Patterns.Count; i++)
            {
                if (row.Patterns[i] is not Erlang.Pattern.Variable arg || IsWildcard(arg))
                {
                    return null;
                }

                switch (call.Arguments[i])
                {
                    case Expr.Variable value when value.Name == arg.Name:
                        break;
                    case Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable prior,
                        Right: Expr.Literal { Value: Integer }
                    } change when step is null && prior.Name == arg.Name:
                        step = change;
                        counter = i;
                        break;
                    case Expr.List { Items.Count: 1 or 2, Tail: Expr.Variable original } cons
                        when accumulator < 0 && original.Name == arg.Name:
                        accumulator = i;
                        foreach (var item in cons.Items)
                        {
                            if (item is Expr.Literal { Value: Integer literal })
                            {
                                items.Add(literal);
                            }
                            else if (item is Expr.Variable element && element.Name == alias?.Name)
                            {
                                items.Add(first);
                            }
                            else
                            {
                                return null;
                            }
                        }
                        break;
                    default:
                        return null;
                }
            }

            return new(
                first,
                second,
                accumulator,
                items.ToArray(),
                counter,
                step,
                call
            );
        }

        private sealed record PrefixReturn(Integer Key, Integer Sentinel, Expr.Call Convert);

        private PrefixReturn? ReadPrefixReturn(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer key }],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable count,
                        Erlang.Pattern.Literal { Value: Integer sentinel }],
                    Body: Expr.Tuple { Items: [Expr.Call convert, Expr.Variable rest, Expr.Variable line] }
                }
                || !DistinctBindings(tail, acc, count) || rest.Name != tail.Name || line.Name != count.Name
                || !MatchesVariables(convert.Arguments, acc) || !TryResolveOrdinaryCallTarget(convert, out _))
            {
                return null;
            }

            return new(key, sentinel, convert);
        }

        private void EmitPrefixReturn(PrefixReturn exit, int alternate)
        {
            owner.Op(ExactEqualTest, LabelTag, alternate);
            owner.EmitTypedRegister(3, IntegerTypeBits);
            owner.LiteralOperand(exit.Sentinel);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(exit.Convert, location);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(alternate);
        }

        private bool TryEmitNestedCharacterScan(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity + 3 >= FirstReservedXRegister
                || function.Clauses is not [_, _, .., var any, { Guard: null, Patterns: [var nil, ..] } empty]
                || !IsEmptyListPattern(nil) || !IndependentVariables(empty.Patterns.Skip(1))
                || ReadPrefixTransfer(any) is not { First: null, Prepend: [null], Step: null } general)
            {
                return false;
            }

            int width = function.Arity;
            int accumulator = general.Accumulator;
            var groups = new Dictionary<Integer, List<PrefixTransfer>>();
            PrefixReturn? exit = null;
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (ReadPrefixTransfer(row) is not { First: { } first } action)
                {
                    if (exit is not null || ReadPrefixReturn(row) is not { } terminal || groups.ContainsKey(terminal.Key))
                    {
                        return false;
                    }

                    exit = terminal;
                    continue;
                }

                if (!groups.TryGetValue(first, out var group))
                {
                    group = [];
                    groups.Add(first, group);
                }

                // Only disjoint second keys can be reordered. A whole-head
                // alternative would have to precede or follow this column.
                if (group.Any(old => old.Second is null || action.Second is null || old.Second.Equals(action.Second))
                    || action.Accumulator >= 0 && action.Accumulator != accumulator
                    || action.Second is null && (action.Prepend.Length > 1 || action.Prepend.Any(x => x is null)))
                {
                    return false;
                }
                group.Add(action);
            }

            if (groups.Count < 2 || groups.Values.Any(g => g.Count == 2) || !groups.Values.Any(g => g.Count > 1))
            {
                return false;
            }

            Expr.Call? thrown = null;
            if (exit is not null)
            {
                if (accumulator != 1 || !groups.TryGetValue(exit.Key, out var alternatives) || alternatives is not [{ Second: null }]
                    || empty.Body is not Expr.Call { Function: AutoImportNames.Throw, Arguments: [Expr.Literal] } stop
                    || !owner.ResolvesErlangBif(stop) || !HasOnlyLocalCalls(
                        function,
                        width,
                        (caller, call) =>
                        call.Arguments[3] is Expr.Literal { Value: Integer } ||
                        caller.Name == function.Name && caller.Arity == width
                        && (ReferenceEquals(call, general.Tail) || groups.Values.SelectMany(g => g).Any(action => ReferenceEquals(call, action.Tail)))
                    ))
                {
                    return false;
                }

                // Induction over the closed callers: the depth starts at an
                // integer and can only be forwarded or changed by an integer.
                thrown = ReadStackFreeThrow(stop, requireCallerHandler: true) ?? stop;
            }
            else if (empty.Body is not Expr.Variable output || empty.Patterns[accumulator] is not Erlang.Pattern.Variable result
                || IsWildcard(result) || output.Name != result.Name)
            {
                return false;
            }

            int head = width;
            int secondKey = head + 1;
            int remainder = secondKey + 1;
            var rows = groups.OrderByDescending(p => p.Key.Value).Select(p =>
                (Key: p.Key, Start: Label(), Alternate: exit is not null && p.Key.Equals(exit.Key) ? Label() : 0,
                 Arms: p.Value.OrderByDescending(t => t.Second?.Value).Select(t => (Plan: t, Target: p.Value.Count == 1 ? 0 : Label())).ToArray())).ToArray();
            int fallback = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                head,
                XRegisterTag,
                0
            );
            owner.EmitMembershipSelect(head, fallback, rows.Reverse().Select(p => ((Term)p.Key, p.Start)));
            foreach (var row in rows)
            {
                Mark(row.Start);
                if (row.Alternate != 0)
                {
                    EmitPrefixReturn(exit!, row.Alternate);
                }

                if (row.Arms[0].Plan.Second is not null)
                {
                    // Keep X0 on a second-key miss. Only the matching arm
                    // consumes the second cell and transfers its tail.
                    owner.EmitNonemptyList(0, fallback);
                    owner.EmitListParts(
                        0,
                        XRegisterTag,
                        secondKey,
                        XRegisterTag,
                        remainder
                    );
                    if (row.Arms.Length == 1)
                    {
                        EmitExactInput(secondKey, row.Arms[0].Plan.Second!, fallback);
                    }
                    else
                    {
                        owner.EmitMembershipSelect(secondKey, fallback, row.Arms.Reverse().Select(a => ((Term)a.Plan.Second!, a.Target)));
                    }
                }

                foreach (var arm in row.Arms)
                {
                    if (arm.Target != 0)
                    {
                        Mark(arm.Target);
                    }
                    Transfer(arm.Plan);
                }
            }

            Mark(fallback);
            Transfer(general);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            if (thrown is null)
            {
                owner.MoveToX0(XRegisterTag, accumulator);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }
            else
            {
                var constants = ReadConstantArguments(thrown.Arguments)!;
                for (int i = 1; i < constants.Length; i++)
                {
                    owner.EmitConstant(constants[i], i);
                }
                owner.EmitConstant(constants[0], 0);
                EmitPreparedTail(thrown, location);
            }

            return true;

            void Transfer(PrefixTransfer transfer)
            {
                int live = transfer.First is null ? head + 1 : transfer.Second is null ? width : remainder + 1;
                if (transfer.Step is { } step)
                {
                    var at = location;
                    owner.EmitArithmeticLine(step.SourceLine, ref at);
                    EmitCheckedArithmetic(step.Operator, live);
                    if (exit is not null && transfer.Counter == 3)
                    {
                        owner.EmitTypedRegister(transfer.Counter, IntegerTypeBits);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, transfer.Counter);
                    }
                    owner.LiteralOperand(((Expr.Literal)step.Right).Value);
                    owner.Operand(XRegisterTag, transfer.Counter);
                }

                if (transfer.Prepend.Length > 0)
                {
                    EmitOwnedRecordHeap(ConsHeapWords * transfer.Prepend.Length, live);
                    int tail = accumulator;
                    for (int i = transfer.Prepend.Length - 1; i >= 0; i--)
                    {
                        int destination = i == 0 ? accumulator : 0;
                        var item = transfer.Prepend[i];
                        EmitBranchCons(() =>
                        {
                            if (item is null)
                            {
                                owner.Operand(XRegisterTag, head);
                            }
                            else
                            {
                                owner.LiteralOperand(item);
                            }
                        }, tail, destination);
                        tail = destination;
                    }
                }

                if (transfer.Second is not null)
                {
                    owner.MoveToX0(XRegisterTag, remainder);
                }

                EmitPreparedTail(transfer.Tail, location);
            }
        }

        private sealed record CursorTransferPrefix(Integer Key, Expr.Call Call, CursorBand? Range);
        private sealed record CursorTransfer(
            CursorBand Primary,
            Expr.Call Next,
            CursorBand? Secondary,
            CursorTransferPrefix[] Literals
        );

        private (CursorBand Range, Expr.Call Call)? ReadCharacterTransfer(Clause row)
        {
            if (row is not
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ch], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable stack, Erlang.Pattern.Variable at
                    ],
                    Body: Expr.Call call
                } || !DistinctBindings(
                    ch,
                    tail,
                    stack,
                    at
                ) || !MatchesVariables(
                    call.Arguments,
                    ch,
                    tail,
                    stack,
                    at
                )
                || !HasOrdinaryClosedTryTarget(call) || ReadCursorBand(row.Guard, ch) is not { } range)
            {
                return null;
            }

            return (range, call);
        }

        private CursorTransferPrefix? ReadCursorTransferPrefix(Clause row)
        {
            if (row is not
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }, ..], Tail: Erlang.Pattern.Variable tail } list,
                        Erlang.Pattern.Variable stack, Erlang.Pattern.Variable at
                    ],
                    Body: Expr.Call { Arguments: [Expr.Literal inserted, ..] } call
                } || !DistinctBindings(tail, stack, at) || !HasOrdinaryClosedTryTarget(call) || !inserted.Value.Equals(key))
            {
                return null;
            }

            var rest = call.Arguments.Skip(1).ToArray();
            if (row.Guard is null && list.Items.Count == 1 && MatchesVariables(
                rest,
                tail,
                stack,
                at
            ))
            {
                return new(key, call, null);
            }
            if (list.Items is [_, Erlang.Pattern.Variable ch] && DistinctBindings(
                ch,
                tail,
                stack,
                at
            )
                && MatchesVariables(
                    rest,
                    ch,
                    tail,
                    stack,
                    at
                ) && ReadCursorInterval(row.Guard, ch) is { } range)
            {
                return new(key, call, new(range.Low, range.High));
            }

            return null;
        }

        private CursorTransfer[]? ReadCursorTransfers(
            IReadOnlyList<Clause> rows,
            ref int index,
            long baseLine,
            out long finalLimit
        )
        {
            finalLimit = long.MaxValue;
            var result = new List<CursorTransfer>();
            while (index < rows.Count && ReadCharacterTransfer(rows[index]) is { } first)
            {
                index++;
                if (first.Range.Low <= baseLine || first.Range.High > finalLimit || first.Range.Except is not null)
                {
                    return null;
                }

                var prefixes = new List<CursorTransferPrefix>();
                while (index < rows.Count && ReadCursorTransferPrefix(rows[index]) is { } prefix)
                {
                    prefixes.Add(prefix);
                    index++;
                }

                CursorBand? second = null;
                if (index < rows.Count && ReadCharacterTransfer(rows[index]) is { Range.Except: not null } last)
                {
                    if (last.Call.Function != first.Call.Function || last.Range.Low <= first.Range.High
                        || last.Range.High > finalLimit
                        || prefixes.Any(p => p.Range is not null || p.Key.Value <= first.Range.High || p.Key.Value >= last.Range.Low))
                    {
                        return null;
                    }
                    second = last.Range;
                    finalLimit = last.Range.High;
                    index++;
                }
                else if (prefixes.Count < 2 || prefixes.Any(p => p.Range is null || p.Key.Value <= baseLine || p.Key.Value >= first.Range.Low)
                    || prefixes.Select(p => p.Key).Distinct().Count() != prefixes.Count)
                {
                    return null;
                }
                result.Add(new(
                    first.Range,
                    first.Call,
                    second,
                    prefixes.ToArray()
                ));
            }

            return result.Count > 0 && result[0].Secondary is not null ? result.ToArray() : null;
        }

        private void EmitCursorTransfers(CursorTransfer[] transfers, long baseLine, int fallback)
        {
            long? upper = null;
            foreach (var item in transfers)
            {
                int next = Label();
                int action = Label();
                var first = item.Primary;
                if (item.Secondary is { } last)
                {
                    EmitBandLower(
                        3,
                        first,
                        next,
                        baseLine,
                        upper
                    );
                    EmitBandUpper(
                        3,
                        first,
                        action,
                        true,
                        upper
                    );
                    foreach (var literal in item.Literals)
                    {
                        int notEqual = Label();
                        owner.Op(ExactEqualTest, LabelTag, notEqual);
                        EmitBandInput(3, first.High, upper);
                        owner.LiteralOperand(literal.Key);
                        for (int i = 2; i >= 0; i--)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                i,
                                XRegisterTag,
                                i + 1
                            );
                        }
                        owner.EmitConstant(literal.Key, 0);
                        EmitRegisterTailTarget(literal.Call, 4);
                        Mark(notEqual);
                    }
                    EmitBandLower(
                        3,
                        last,
                        next,
                        first.High,
                        upper
                    );
                    EmitBandUpper(
                        3,
                        last,
                        fallback,
                        false,
                        upper
                    );
                    owner.Op(NumericNotEqualTest, LabelTag, next);
                    owner.EmitTypedRegister(
                        3,
                        NumberTypeBits,
                        last.Low,
                        last.High
                    );
                    owner.LiteralOperand(last.Except!);
                    Mark(action);
                    Transfer(item.Next);
                    upper = last.High;
                }
                else
                {
                    EmitBandLower(
                        3,
                        first,
                        action,
                        baseLine,
                        upper
                    );
                    EmitBandUpper(
                        3,
                        first,
                        next,
                        false,
                        upper
                    );
                    Transfer(item.Next);
                    Mark(action);
                    var table = item.Literals.OrderByDescending(p => p.Key.Value).Select(p => (p, Entry: Label())).ToArray();
                    owner.EmitMembershipSelect(
                        3,
                        next,
                        table.Reverse().Select(v => ((Term)v.p.Key, v.Entry)),
                        NumberTypeBits,
                        (baseLine, first.Low)
                    );
                    foreach (var (prefix, entry) in table)
                    {
                        Mark(entry);
                        owner.EmitNonemptyList(0, next);
                        owner.EmitListParts(
                            0,
                            XRegisterTag,
                            4,
                            XRegisterTag,
                            5
                        );
                        EmitCursorInterval(4, (prefix.Range!.Low, prefix.Range.High), next);
                        owner.MoveRegister(
                            XRegisterTag,
                            1,
                            XRegisterTag,
                            3
                        );
                        owner.MoveRegister(
                            XRegisterTag,
                            4,
                            XRegisterTag,
                            1
                        );
                        owner.MoveRegister(
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            4
                        );
                        owner.MoveRegister(
                            XRegisterTag,
                            5,
                            XRegisterTag,
                            2
                        );
                        owner.EmitConstant(prefix.Key, 0);
                        EmitRegisterTailTarget(prefix.Call, 5);
                    }
                }
                Mark(next);
            }

            void Transfer(Expr.Call call)
            {
                for (int i = 2; i >= 0; i--)
                {
                    owner.Op(Swap, XRegisterTag, i);
                    owner.Operand(XRegisterTag, i + 1);
                }
                EmitRegisterTailTarget(call, 4);
            }
        }

        private sealed record CursorSymbol(
            Integer Second,
            Integer? Third,
            Term Tag,
            Expr.Call Call
        );
        private sealed record CursorSymbols(
            Integer Key,
            CursorSymbol[] Pairs,
            CursorSymbol? Long,
            CursorChoice? Decision
        );

        private CursorSymbols[]? ReadCursorSymbols(
            FunctionDefinition function,
            int index,
            long low,
            long high
        )
        {
            var pairs = new Dictionary<Integer, List<CursorSymbol>>();
            var cases = new Dictionary<Integer, CursorChoice>();
            for (; index < function.Clauses.Count - 2; index++)
            {
                if (function.Clauses[index] is not
                    {
                        Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer first }, ..], Tail: Erlang.Pattern.Variable tail } list,
                            Erlang.Pattern.Variable stack, Erlang.Pattern.Variable at
                        ], Body: var body
                    }
                    || !DistinctBindings(tail, stack, at) || first.Value <= low || first.Value > high || cases.ContainsKey(first))
                {
                    return null;
                }
                if (list.Items.Count == 1 && body is Expr.Case branch && !pairs.ContainsKey(first)
                    && ReadCursorChoice(
                        branch,
                        tail,
                        stack,
                        at
                    ) is { } choice)
                {
                    cases.Add(first, choice);
                    continue;
                }

                if (list.Items is not [_, Erlang.Pattern.Literal { Value: Integer second }, ..] || list.Items.Count > 3
                    || body is not Expr.Call
                    {
                        Arguments: [
                        Expr.Variable rest, Expr.List
                        {
                            Items: [Expr.Tuple { Items: [var token, Expr.Variable pos] }], Tail: Expr.Variable previous
                        },
                        Expr.Variable same
                    ]
                    } call || !HasOrdinaryClosedTryTarget(call) || rest.Name != tail.Name || pos.Name != at.Name
                    || previous.Name != stack.Name || same.Name != at.Name || !TryFoldSourceConstant(token, out var tag))
                {
                    return null;
                }
                Integer? third = null;
                if (list.Items.Count == 3)
                {
                    if (list.Items[2] is not Erlang.Pattern.Literal { Value: Integer last })
                    {
                        return null;
                    }
                    third = last;
                }
                if (!pairs.TryGetValue(first, out var members))
                {
                    members = [];
                    pairs.Add(first, members);
                }
                if (members.Any(item => item.Second.Equals(second) && item.Third is null))
                {
                    return null;
                }
                members.Add(new(
                    second,
                    third,
                    tag,
                    call
                ));
            }

            if (cases.Count + pairs.Count < 2 || cases.Values.Any(item => item.Merge is not null) && !HasTupleStackSeeds(function, 1))
            {
                return null;
            }

            var result = cases.Select(pair => new CursorSymbols(
                pair.Key,
                [],
                null,
                pair.Value
            )).ToList();
            foreach (var (key, entries) in pairs)
            {
                var shortForms = entries.Where(item => item.Third is null).OrderByDescending(item => item.Second.Value).ToArray();
                var longForms = entries.Where(item => item.Third is not null).ToArray();
                if (shortForms.Length == 0 || longForms.Length > 1
                    || longForms.Length == 1 && (shortForms.Length != 1 || !shortForms[0].Second.Equals(longForms[0].Second)))
                {
                    return null;
                }
                result.Add(new(
                    key,
                    shortForms,
                    longForms.FirstOrDefault(),
                    null
                ));
            }

            return result.OrderByDescending(p => p.Key.Value).ToArray();
        }

        private void EmitCursorSymbols(
            CursorSymbols[] symbols,
            long lower,
            long upper,
            int fallback,
            List<Action> failures
        )
        {
            var arms = symbols.Select(p => (p, Entry: Label())).ToArray();
            owner.EmitMembershipSelect(
                3,
                fallback,
                arms.Reverse().Select(a => ((Term)a.p.Key, a.Entry)),
                NumberTypeBits,
                (lower, upper)
            );
            foreach (var (arm, label) in arms)
            {
                Mark(label);
                if (arm.Decision is { } choice)
                {
                    EmitCursorChoice(choice, failures);
                    continue;
                }

                owner.EmitNonemptyList(0, fallback);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    5
                );
                if (arm.Pairs.Length > 1)
                {
                    var rows = arm.Pairs.Select(row => (row, Start: Label())).ToArray();
                    owner.EmitMembershipSelect(4, fallback, rows.Reverse().Select(p => ((Term)p.row.Second, p.Start)));
                    foreach (var (item, entry) in rows)
                    {
                        Mark(entry);
                        Construct(item, 5);
                    }
                    continue;
                }

                owner.Op(ExactEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(arm.Pairs[0].Second);
                if (arm.Long is { } extended)
                {
                    int shorter = Label();
                    owner.EmitNonemptyList(5, shorter);
                    owner.EmitListParts(
                        5,
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        3
                    );
                    owner.Op(ExactEqualTest, LabelTag, shorter);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(extended.Third!);
                    Construct(extended, 3);
                    Mark(shorter);
                }
                Construct(arm.Pairs[0], 5);
            }

            void Construct(CursorSymbol symbol, int rest)
            {
                EmitOwnedRecordHeap(3 + ConsHeapWords, rest + 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(symbol.Tag);
                owner.Operand(XRegisterTag, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
                owner.MoveToX0(XRegisterTag, rest);
                EmitRegisterTailTarget(symbol.Call, 3);
            }
        }

        private sealed record CursorSkip(
            Term Key,
            Expr.Binary Change,
            Term Amount,
            Expr.Call Continue,
            CursorBand Range,
            Expr.Call Skip
        );

        private CursorSkip? ReadCursorSkip(Clause changed, Clause unchanged)
        {
            if (changed is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal key], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable stack, Erlang.Pattern.Variable start
                    ],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable suffix, Expr.Variable previous,
                        Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable at, Right: var amount } update
                    ]
                    } next
                } || !DistinctBindings(tail, stack, start) || tail.Name != suffix.Name || stack.Name != previous.Name
                || start.Name != at.Name || !HasOrdinaryClosedTryTarget(next) || !TryFoldSourceConstant(amount, out var delta)
                || unchanged is not
                {
                    Guard: { } guard, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ch], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable input, Erlang.Pattern.Variable position
                    ], Body: Expr.Call skip
                }
                || !DistinctBindings(
                    ch,
                    rest,
                    input,
                    position
                ) || !HasOrdinaryClosedTryTarget(skip)
                || !MatchesVariables(
                    skip.Arguments,
                    rest,
                    input,
                    position
                )
                || ReadCursorInterval(guard, ch) is not { } range)
            {
                return null;
            }

            return new(
                key.Value,
                update,
                delta,
                next,
                new(range.Low, range.High),
                skip
            );
        }

        private sealed record CursorDefault(
            Expr.Call Convert,
            Expr.Call Next,
            EntryCall[] Finish,
            Atom Tag
        );

        private CursorDefault? ReadCursorDefault(Clause general, Clause last)
        {
            if (general is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ch], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable stack, Erlang.Pattern.Variable at
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable key,
                            Value: Expr.Call { Arguments: [Expr.List { Items: [Expr.Variable head], Tail: null }] } convert
                        },
                        Expr.Call
                        {
                            Arguments: [
                            Expr.Variable tail,
                            Expr.List { Items: [Expr.Tuple tuple], Tail: Expr.Variable previous },
                            Expr.Variable position
                        ]
                        } step
                    ]
                    }
                }
                || !DistinctBindings(
                    ch,
                    rest,
                    stack,
                    at,
                    key
                ) || ch.Name != head.Name || tail.Name != rest.Name
                || !MatchesVariables(tuple.Items, key, at) || stack.Name != previous.Name || at.Name != position.Name
                || !TryResolveOrdinaryCallTarget(convert, out var module) || !HasOrdinaryClosedTryTarget(step)
                || last is not
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable values, var unused],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var finish },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable field] }
                    ]
                    }
                } || !IsEmptyListPattern(nil) || !DistinctBindings(values, result) || !IndependentVariables([unused], values, result)
                || field.Name != result.Name || ReadProjectionChain(finish, values.Name) is not { } chain)
            {
                return null;
            }

            return new(
                convert with { Module = module },
                step,
                chain,
                tag
            );
        }

        private bool TryEmitGuardedCursorDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3
                || function.Clauses is not [var advance, var skip, _, _, .., var general, var empty]
                || ReadCursorSkip(advance, skip) is not { } leading || ReadCursorDefault(general, empty) is not { } ending)
            {
                return false;
            }

            int index = 2;
            if (ReadCursorTransfers(
                function.Clauses,
                ref index,
                leading.Range.High,
                out var upper
            ) is not { } transfers
                || ReadCursorSymbols(
                    function,
                    index,
                    leading.Range.High,
                    upper
                ) is not { } literals)
            {
                return false;
            }

            int spacing = Label();
            int characters = Label();
            int fallback = Label();
            int end = Label();
            var failures = new List<Action>();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, spacing);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(leading.Key);
            var at = location;
            EmitAccumulatorOperation(
                leading.Change,
                3,
                () =>
            {
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(leading.Amount);
            },
                2,
                ref at
            );
            EmitRegisterTailTarget(leading.Continue, 3);
            Mark(spacing);
            EmitBandLower(3, leading.Range, fallback);
            EmitBandUpper(
                3,
                leading.Range,
                characters,
                false
            );
            EmitRegisterTailTarget(leading.Skip, 3);
            Mark(characters);
            EmitCursorTransfers(transfers, leading.Range.High, fallback);
            EmitCursorSymbols(
                literals,
                leading.Range.High,
                upper,
                fallback,
                failures
            );

            Mark(fallback);
            EmitFrameAllocation(4, 3, ConsHeapWords);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 0);
            at = EmitBranchCall(ending.Convert, location);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                2,
                1
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                ending.Next,
                null,
                [],
                []
            ), at, 3);

            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitProjectionChain(ending.Finish);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(ending.Tag, 0);
            owner.EmitFrameReturn(0);
            foreach (var emit in failures)
            {
                emit();
            }

            return true;
        }
    }
}
