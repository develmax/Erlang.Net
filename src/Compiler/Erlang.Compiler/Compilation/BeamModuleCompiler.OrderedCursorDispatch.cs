using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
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
