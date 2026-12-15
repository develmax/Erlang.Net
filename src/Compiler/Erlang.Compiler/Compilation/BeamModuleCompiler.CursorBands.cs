using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorBand(
            long Low,
            long High,
            bool OpenLow = false,
            bool OpenHigh = false,
            Integer? Except = null
        );

        private static CursorBand? ReadCursorBand(Expr? guard, Erlang.Pattern.Variable input)
        {
            if (guard is null || IsWildcard(input)
                || PredicateConjuncts(guard).ToArray() is not [
                    Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual or ErlangOperators.Greater,
                    Left: Expr.Variable a, Right: Expr.Literal { Value: Integer lo }
                } left,
                    Expr.Binary
                {
                    Operator: ErlangOperators.LessOrEqual or ErlangOperators.Less,
                    Left: Expr.Variable b, Right: Expr.Literal { Value: Integer hi }
                } right, ..
                ] tests || a.Name != input.Name || b.Name != input.Name || tests.Length > 3
                || lo.Value >= hi.Value || lo.Value < long.MinValue || hi.Value > long.MaxValue)
            {
                return null;
            }

            Integer? except = null;
            if (tests.Length == 3)
            {
                if (tests[2] is not Expr.Binary
                    {
                        Operator: ErlangOperators.NumericNotEqual, Left: Expr.Variable v, Right: Expr.Literal { Value: Integer point }
                    } || v.Name != input.Name || point.Value < lo.Value || point.Value > hi.Value)
                {
                    return null;
                }
                except = point;
            }

            return new(
                (long)lo.Value,
                (long)hi.Value,
                left.Operator == ErlangOperators.Greater,
                right.Operator == ErlangOperators.Less,
                except
            );
        }

        // A failed lower comparison rules out every later interval. A failed
        // upper comparison still permits non-numbers until a finite upper bound.
        private static CursorBand[]? ReadCursorUnion(Expr? guard, Erlang.Pattern.Variable variable)
        {
            var result = new List<CursorBand>();
            if (guard is null || !Visit(guard))
            {
                return null;
            }

            return result.ToArray();

            bool Visit(Expr term)
            {
                if (term is Expr.Binary { Operator: ErlangOperators.OrElse } alternatives)
                {
                    return Visit(alternatives.Left) && Visit(alternatives.Right);
                }
                if (ReadCursorBand(term, variable) is not { Except: null } interval
                    || result.Count > 0 && result[^1].High >= interval.Low)
                {
                    return false;
                }
                result.Add(interval);

                return true;
            }
        }

        private void EmitBandInput(int register, long? lower, long? upper)
        {
            if (lower is null && upper is null)
            {
                owner.Operand(XRegisterTag, register);
            }
            else
            {
                owner.EmitTypedRegister(
                    register,
                    upper is null ? AnyTypeBits : NumberTypeBits,
                    lower,
                    upper
                );
            }
        }

        private void EmitBandLower(
            int input,
            CursorBand band,
            int miss,
            long? lower = null,
            long? upper = null
        )
        {
            owner.Op(band.OpenLow ? IsLess : IsGreaterOrEqual, LabelTag, miss);
            if (band.OpenLow)
            {
                owner.LiteralOperand(Term.I(band.Low));
                EmitBandInput(input, lower, upper);
            }
            else
            {
                EmitBandInput(input, lower, upper);
                owner.LiteralOperand(Term.I(band.Low));
            }
        }

        private void EmitBandUpper(
            int input,
            CursorBand band,
            int target,
            bool inverted,
            long? upper = null
        )
        {
            owner.Op(inverted != band.OpenHigh ? IsLess : IsGreaterOrEqual, LabelTag, target);
            if (band.OpenHigh)
            {
                EmitBandInput(input, band.Low, upper);
                owner.LiteralOperand(Term.I(band.High));
            }
            else
            {
                owner.LiteralOperand(Term.I(band.High));
                EmitBandInput(input, band.Low, upper);
            }
        }

        private void EmitCursorUnion(
            int input,
            CursorBand[] bands,
            int failure,
            int last
        )
        {
            int accepted = Label();
            long? lower = null;
            for (int i = 0; i < bands.Length; i++)
            {
                EmitBandLower(
                    input,
                    bands[i],
                    failure,
                    lower
                );
                bool more = i + 1 < bands.Length;
                EmitBandUpper(
                    input,
                    bands[i],
                    more ? accepted : last,
                    more
                );
                lower = bands[i].High;
            }
            Mark(accepted);
        }

        private sealed record ScanRange(CursorBand Band, Integer[] Exclusions, Expr.Call Next);

        private ScanRange? ReadScanRange(Clause row)
        {
            if (row is not
                {
                    Guard: { } guard, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable acc, Erlang.Pattern.Variable count],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable rest, Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable saved }, Expr.Variable line]
                    } call
                }
                || !DistinctBindings(
                    head,
                    tail,
                    acc,
                    count
                ) || rest.Name != tail.Name || value.Name != head.Name
                || acc.Name != saved.Name || count.Name != line.Name || !HasOrdinaryClosedTryTarget(call)
                || PredicateConjuncts(guard).ToArray() is not [
                    Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable lower, Right: Expr.Literal { Value: Integer low } },
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable upper, Right: Expr.Literal { Value: Integer high } }, ..] tests
                || lower.Name != head.Name || upper.Name != head.Name || low.Value < long.MinValue || high.Value > long.MaxValue
                || low.Value >= high.Value)
            {
                return null;
            }

            var excluded = new HashSet<Integer>();
            foreach (var test in tests.Skip(2))
            {
                if (test is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable variable,
                        Right: Expr.Literal { Value: Integer point }
                    }
                    || variable.Name != head.Name || point.Value < low.Value || point.Value > high.Value || !excluded.Add(point))
                {
                    return null;
                }
            }

            return new(new CursorBand((long)low.Value, (long)high.Value), excluded.OrderBy(x => x.Value).ToArray(), call);
        }

        private sealed record ScanStep(
            Integer Key,
            Expr.Call Call,
            bool Keep,
            bool Prepend,
            Expr.Binary? Advance
        );

        private ScanStep? ReadScanStep(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var source, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable counter],
                    Body: Expr.Call call
                } || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            if (source is AliasPattern alias && TryReadPatternAlias(alias, out var list, out var pattern)
                && pattern is Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer held }], Tail: { } ignored }
                && IsEffectWildcard(ignored) && DistinctBindings(list, acc, counter) && MatchesVariables(
                    call.Arguments,
                    list,
                    acc,
                    counter
                ))
            {
                return new(
                    held,
                    call,
                    true,
                    false,
                    null
                );
            }

            if (source is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }], Tail: Erlang.Pattern.Variable tail }
                || !IndependentVariables([tail, acc, counter]) || IsWildcard(counter))
            {
                return null;
            }

            if (call.Arguments is [Expr.Variable current, _] && current.Name == counter.Name)
            {
                return new(
                    key,
                    call,
                    false,
                    false,
                    null
                );
            }

            if (call.Arguments is not [Expr.Variable rest, var middle, var end] || rest.Name != tail.Name)
            {
                return null;
            }

            if (middle is Expr.List { Items: [Expr.Literal { Value: Integer item }], Tail: Expr.Variable into }
                && item.Equals(key) && into.Name == acc.Name && end is Expr.Variable carried && carried.Name == counter.Name)
            {
                return new(
                    key,
                    call,
                    false,
                    true,
                    null
                );
            }

            if (middle is not Expr.Variable saved || saved.Name != acc.Name)
            {
                return null;
            }

            if (end is Expr.Variable same && same.Name == counter.Name)
            {
                return new(
                    key,
                    call,
                    false,
                    false,
                    null
                );
            }

            return end is Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable input, Right: Expr.Literal { Value: Integer } } advance
                && input.Name == counter.Name ? new(
                    key,
                    call,
                    false,
                    false,
                    advance
                ) : null;
        }

        private bool TryEmitGuardedCharacterScan(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [_, _, .., { Guard: null, Body: Expr.Call otherwise } fallback,
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable line],
                    Body: Expr.Call { Arguments: [Expr.Variable number, var message] } end
                }]
                || !IsEmptyListPattern(empty) || IsWildcard(line) || unused.Name == line.Name || number.Name != line.Name
                || !TryFoldSourceConstant(message, out var error) || !HasOrdinaryClosedTryTarget(end) || !HasOrdinaryClosedTryTarget(otherwise))
            {
                return false;
            }

            var ranges = new List<ScanRange>();
            var steps = new SortedDictionary<long, ScanStep>();
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (steps.Count == 0 && ReadScanRange(row) is { } range)
                {
                    ranges.Add(range);
                }
                else if (ReadScanStep(row) is not { } step || step.Key.Value < long.MinValue || step.Key.Value > long.MaxValue
                    || !steps.TryAdd((long)step.Key.Value, step))
                {
                    return false;
                }
            }

            if (steps.Count < 2 || steps.Values.Any(s => s.Call.Arguments.Count == 2
                    && (s.Call.Function != end.Function || !TryFoldSourceConstant(s.Call.Arguments[1], out var reason) || !error.Equals(reason))))
            {
                return false;
            }

            Term? prefix = null;
            bool seeded = false;
            if (ranges.Count == 0)
            {
                if (fallback.Patterns is not [AliasPattern alias, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable at]
                    || !TryReadPatternAlias(alias, out var whole, out var shape)
                    || shape is not Erlang.Pattern.List { Items: [var skipped], Tail: { } rest }
                    || !IsEffectWildcard(skipped) || !IsEffectWildcard(rest) || !DistinctBindings(whole, acc, at)
                    || !MatchesVariables(
                        otherwise.Arguments,
                        whole,
                        acc,
                        at
                    ))
                {
                    return false;
                }
            }
            else
            {
                if (ranges.Count < 3 || ranges[^1].Exclusions.Length < 2 || ranges[^1].Band.Low <= ranges[0].Band.High
                    || ranges.Any(r => r.Next.Function != ranges[0].Next.Function)
                    || ranges.SkipLast(1).Any(r => r.Exclusions.Length != 0)
                    || ranges.SkipLast(1).Zip(ranges.Skip(1).SkipLast(1)).Any(p => p.First.Band.Low <= p.Second.Band.High)
                    || steps.Keys.Any(k => k >= ranges[^1].Band.Low || ranges.Any(r => k >= r.Band.Low && k <= r.Band.High))
                    || fallback.Patterns is not [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable t },
                        Erlang.Pattern.Variable saved, Erlang.Pattern.Variable counter]
                    || !DistinctBindings(h, saved, counter) || !IndependentVariables(
                        [t],
                        h,
                        saved,
                        counter
                    )
                    || otherwise.Arguments is not [Expr.Variable n, Expr.Tuple
                    {
                        Items: [var key,
                        Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable old }]
                    }]
                    || n.Name != counter.Name || h.Name != value.Name || old.Name != saved.Name
                    || !TryFoldSourceConstant(key, out prefix))
                {
                    return false;
                }

                // A closed entry whose accumulator is always [] can overwrite
                // that argument. A whole-list alias still requires the input.
                seeded = !steps.Values.Any(s => s.Keep || !s.Prepend && s.Call.Arguments.Count != 2)
                    && HasNilFoldSeeds(function, [], 1);
            }

            int head = seeded ? 1 : 3;
            int tail = seeded ? 0 : 4;
            int live = seeded ? 3 : 5;
            var bands = ranges.Select((_, index) => index == 0 ? 0 : Label()).ToArray();
            int accept = ranges.Count == 0 ? 0 : Label();
            int select = ranges.Count == 0 ? 0 : Label();
            // The first interval starts in the entry block, without a label.
            var actions = new List<(ScanStep Step, int Entry)>();
            var table = new List<(Term Key, int Label)>();
            var shared = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var step in steps.Values.Reverse())
            {
                if (step.Call.Arguments.Count == 2 || !step.Prepend && !step.Keep && step.Advance is null)
                {
                    continue;
                }
                int target = Label();
                actions.Add((step, target));
                table.Add((step.Key, target));
            }

            foreach (var step in steps.Values.Reverse().Where(s => s.Call.Arguments.Count == 3 && !s.Prepend && !s.Keep && s.Advance is null))
            {
                if (!shared.TryGetValue(step.Call.Function, out int target))
                {
                    target = Label();
                    shared.Add(step.Call.Function, target);
                    actions.Add((step, target));
                }
                table.Add((step.Key, target));
            }

            int fallbackLabel = Label();
            int nil = Label();
            int reject = steps.Values.Any(s => s.Call.Arguments.Count == 2) ? Label() : nil;
            foreach (var step in steps.Values.Where(s => s.Call.Arguments.Count == 2))
            {
                table.Add((step.Key, reject));
            }

            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                head,
                XRegisterTag,
                tail
            );
            if (ranges.Count != 0)
            {
                // On a lower-bound miss we retain a numeric upper bound.
                // On an upper-bound miss only the last, higher band can win.
                for (int i = 0; i < ranges.Count - 1; i++)
                {
                    if (i > 0)
                    {
                        Mark(bands[i]);
                    }
                    long? upper = i == 0 ? null : ranges[i - 1].Band.Low;
                    bool last = i == ranges.Count - 2;
                    EmitBandLower(
                        head,
                        ranges[i].Band,
                        last ? select : bands[i + 1],
                        upper: upper
                    );
                    EmitBandUpper(
                        head,
                        ranges[i].Band,
                        last ? accept : bands[^1],
                        last,
                        upper
                    );
                    if (!last)
                    {
                        JumpTo(accept);
                    }
                }

                Mark(bands[^1]);
                var final = ranges[^1];
                owner.Op(IsGreaterOrEqual, LabelTag, select);
                // All incoming edges missed a closed upper bound. Joining
                // them retains the least of those bounds for the numeric
                // component, even when non-numbers are still possible.
                owner.EmitTypedRegister(head, AnyTypeBits, lower: ranges[^2].Band.High);
                owner.LiteralOperand(Term.I(final.Band.Low));
                EmitBandUpper(
                    head,
                    final.Band,
                    fallbackLabel,
                    false
                );
                owner.EmitMembershipSelect(
                    head,
                    accept,
                    final.Exclusions.Select(point => ((Term)point, fallbackLabel)),
                    NumberTypeBits,
                    (final.Band.Low, final.Band.High)
                );
                Mark(accept);
                Prepend(null);
                Continue(ranges[0].Next, false);
                Mark(select);
                owner.instructions.WriteByte(SelectValue);
                owner.EmitTypedRegister(head, NumberTypeBits, upper: final.Band.Low);
                owner.EmitMembershipSelectTable(fallbackLabel, table.OrderBy(p => ((Integer)p.Key).Value).ToArray());
            }
            else
            {
                owner.EmitMembershipSelect(head, fallbackLabel, table.OrderBy(p => ((Integer)p.Key).Value));
            }

            foreach (var (step, entry) in actions)
            {
                Mark(entry);
                if (step.Prepend)
                {
                    Prepend(step.Key);
                }
                if (step.Advance is { } increment)
                {
                    EmitCounterStep(
                        increment,
                        2,
                        2,
                        null,
                        live
                    );
                }

                Continue(step.Call, step.Keep);
            }

            Mark(fallbackLabel);
            if (prefix is not null)
            {
                EmitOwnedRecordHeap(ConsHeapWords + 3, seeded ? 3 : 4);
                EmitBranchCons(() => owner.Operand(XRegisterTag, head), seeded ? null : 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(prefix);
                owner.Operand(XRegisterTag, 0);
                owner.MoveToX0(XRegisterTag, 2);
            }
            Continue(otherwise, true);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            if (reject != nil)
            {
                Mark(reject);
            }

            owner.EmitConstant(error, 1);
            owner.MoveToX0(XRegisterTag, 2);
            Continue(end, true);

            return true;

            void Continue(Expr.Call call, bool keep)
            {
                if (!keep && tail != 0)
                {
                    owner.MoveToX0(XRegisterTag, tail);
                }

                int width = call.Arguments.Count;
                EmitTailLocal(owner.LocalCallTarget(call.Function, width, entries[(call.Function, width)]), width, null);
            }

            void Prepend(Integer? value)
            {
                if (seeded && value is not null)
                {
                    owner.EmitConstant(Term.List(value), 1);

                    return;
                }

                EmitOwnedRecordHeap(ConsHeapWords, live);
                EmitBranchCons(() =>
                {
                    if (value is null)
                    {
                        owner.Operand(XRegisterTag, head);
                    }
                    else
                    {
                        owner.LiteralOperand(value);
                    }
                }, seeded ? null : 1, 1);
            }
        }

        private bool TryEmitPuncturedBands(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                _, _, _, .., { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal reject }
            ])
            {
                return false;
            }

            var bands = new List<CursorBand>();
            var keys = new SortedDictionary<long, Integer>();
            Term? result = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Body is not Expr.Literal { Value: Atom } accepted || result is not null && !result.Equals(accepted.Value))
                {
                    return false;
                }
                result = accepted.Value;
                if (row is { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer key }] }
                    && key.Value >= long.MinValue && key.Value <= long.MaxValue && keys.TryAdd((long)key.Value, key))
                {
                    continue;
                }
                if (keys.Count > 0 || row.Patterns is not [Erlang.Pattern.Variable input]
                    || ReadCursorBand(row.Guard, input) is not { OpenLow: false, OpenHigh: false } band)
                {
                    return false;
                }
                bands.Add(band);
            }

            if (bands.Count < 3 || bands.Count % 2 == 0 || keys.Count < 2 || bands[^1].Except is not null
                || keys.Keys.First() <= bands[^1].High || keys.Keys.Last() > bands[^2].High)
            {
                return false;
            }
            for (int i = 0; i < bands.Count - 1; i += 2)
            {
                if (bands[i].Except is not null || bands[i + 1].Except is null
                    || bands[i].High >= bands[i + 1].Low || bands.Skip(i + 2).Any(band => band.High > bands[i + 1].High))
                {
                    return false;
                }
            }

            int good = Label();
            int bad = Label();
            long? upper = null;
            for (int i = 0; i < bands.Count - 1; i += 2)
            {
                int next = Label();
                var first = bands[i];
                var second = bands[i + 1];
                EmitBandLower(
                    0,
                    first,
                    next,
                    upper: upper
                );
                EmitBandUpper(
                    0,
                    first,
                    good,
                    true,
                    upper
                );
                EmitBandLower(
                    0,
                    second,
                    next,
                    first.High,
                    upper
                );
                EmitBandUpper(
                    0,
                    second,
                    bad,
                    false,
                    upper
                );
                owner.Op(NumericEqualTest, LabelTag, good);
                owner.EmitTypedRegister(
                    0,
                    NumberTypeBits,
                    second.Low,
                    second.High
                );
                owner.LiteralOperand(second.Except!);
                Mark(next);
                upper = second.High;
            }

            EmitBandLower(
                0,
                bands[^1],
                bad,
                upper: upper
            );
            EmitBandUpper(
                0,
                bands[^1],
                good,
                true,
                upper
            );
            owner.EmitMembershipSelect(
                0,
                bad,
                keys.Values.Select(key => ((Term)key, good)),
                NumberTypeBits,
                (bands[^1].High, bands[^2].High)
            );
            Mark(good);
            owner.EmitLiteralReturn(result!);
            Mark(bad);
            owner.EmitLiteralReturn(reject.Value);

            return true;
        }

        private bool TryEmitTerminatedCursorBands(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable digit], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable at, Erlang.Pattern.Variable run
                    ], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable next, Expr.Variable same, Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable previous }
                    ]
                    } recur
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer terminator }], Tail: Erlang.Pattern.Variable suffix },
                        Erlang.Pattern.Variable index, Erlang.Pattern.Variable stack
                    ], Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call { Arguments: [var prepare, var parameter] } parse },
                        Clauses: [
                        { Guard: { } validate, Patterns: [Erlang.Pattern.Variable item], Body: Expr.Tuple tuple },
                        { Guard: null, Patterns: [var unused], Body: var invalid }
                        ]
                    }
                },
                { Guard: null, Body: var otherwise } fallback
            ]
                || !DistinctBindings(
                    digit,
                    rest,
                    at,
                    run
                ) || !DistinctBindings(
                    suffix,
                    index,
                    stack,
                    item
                )
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || next.Name != rest.Name || same.Name != at.Name || value.Name != digit.Name || previous.Name != run.Name
                || ReadCursorUnion(guard, digit) is not { } accepts || terminator.Value <= accepts[^1].High
                || ReadProjectionChain(prepare, stack.Name) is not { } chain || !TryFoldSourceConstant(parameter, out var argument)
                || !TryResolveOrdinaryCallTarget(parse, out var target) || ReadCursorUnion(validate, item) is not { } allowed
                || !MatchesVariables(
                    tuple.Items,
                    item,
                    suffix,
                    index
                ) || !IndependentVariables(
                    [unused],
                    suffix,
                    index,
                    stack
                )
                || !TryFoldSourceConstant(invalid, out var rejected) || !IndependentVariables(fallback.Patterns)
                || !TryFoldSourceConstant(otherwise, out var absent))
            {
                return false;
            }

            int check = Label();
            int caught = Label();
            int bad = Label();
            int error = Label();
            owner.EmitNonemptyList(0, error);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            EmitCursorUnion(
                3,
                accepts,
                error,
                check
            );
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitRegisterTailTarget(recur, 3);

            Mark(check);
            owner.Op(ExactEqualTest, LabelTag, error);
            owner.EmitTypedRegister(3, AnyTypeBits, lower: accepts[^1].High);
            owner.LiteralOperand(terminator);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.Op(CatchEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, caught);
            owner.MoveToX0(XRegisterTag, 2);
            var source = EmitProjectionChain(chain);
            owner.EmitConstant(argument, 1);
            EmitBranchCall(parse with { Module = target }, source);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 2);
            EmitCursorUnion(
                0,
                allowed,
                bad,
                bad
            );
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(3);
            Mark(bad);
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(3);
            Mark(error);
            owner.EmitLiteralReturn(absent);

            return true;
        }
    }
}
