using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorCalculation(
            Expr.Binary Operation,
            long Low,
            long High,
            int Column,
            Integer? Literal
        );

        private sealed record CursorPolynomial(
            CursorBand[][] Columns, CursorCalculation[] Steps
        );

        // Recognize a left-associated radix fold on contiguous columns. Bounds
        // apply to numbers (both floats and integers). Do not replace any
        // multiply/add pair with a single rounded operation.
        private CursorPolynomial? ReadCursorPolynomial(
            Expr? guard,
            Erlang.Pattern.Variable[] digits,
            Erlang.Pattern.Variable rest,
            Erlang.Pattern.Variable position,
            Expr body
        )
        {
            if (guard is null || digits.Length == 0 || !DistinctBindings([.. digits, rest, position]))
            {
                return null;
            }
            var bounds = new List<CursorBand[]>();
            var predicates = PredicateConjuncts(guard).ToArray();
            int cursor = 0;
            foreach (var digit in digits)
            {
                if (cursor >= predicates.Length)
                {
                    return null;
                }
                if (predicates[cursor] is Expr.Binary { Operator: ErlangOperators.OrElse })
                {
                    if (ReadCursorUnion(predicates[cursor++], digit) is not { } alternatives)
                    {
                        return null;
                    }
                    bounds.Add(alternatives);
                }
                else
                {
                    if (cursor + 1 >= predicates.Length
                        || ReadInclusiveListIntegerBound(predicates[cursor++], digit.Name, true) is not long low
                        || ReadInclusiveListIntegerBound(predicates[cursor++], digit.Name, false) is not long high || low >= high)
                    {
                        return null;
                    }
                    bounds.Add([new(low, high)]);
                }
            }
            if (cursor != predicates.Length)
            {
                return null;
            }

            Expr expression;
            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable computed, Value: var value }, Expr.Tuple tuple
            ]
                } && DistinctBindings([.. digits, rest, position, computed]) && MatchesVariables(
                    tuple.Items,
                    computed,
                    rest,
                    position
                ))
            {
                expression = value;
            }
            else if (body is Expr.Tuple { Items: [var calculation, Expr.Variable suffix, Expr.Variable end] }
                && suffix.Name == rest.Name && end.Name == position.Name)
            {
                expression = calculation;
            }
            else
            {
                return null;
            }

            var steps = new List<CursorCalculation>();
            long lower = bounds[0][0].Low;
            long upper = bounds[0][^1].High;
            if (expression is not Expr.Binary { Operator: ErlangOperators.Minus } subtract
                || !TryFoldSourceConstant(subtract.Right, out var constant) || constant is not Integer offset
                || !Walk(subtract.Left, digits.Length - 1))
            {
                return null;
            }
            steps.Add(new(
                subtract,
                lower,
                upper,
                -1,
                offset
            ));

            return new(bounds.ToArray(), steps.ToArray());

            bool Walk(Expr item, int n)
            {
                if (n == 0)
                {
                    return item is Expr.Variable first && first.Name == digits[0].Name;
                }
                if (item is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Binary { Operator: ErlangOperators.Multiply } multiply,
                        Right: Expr.Variable right
                    } add
                    || right.Name != digits[n].Name || !TryFoldSourceConstant(multiply.Right, out var folded)
                    || folded is not Integer factor || factor.Value <= 0 || !Walk(multiply.Left, n - 1))
                {
                    return false;
                }
                steps.Add(new(
                    multiply,
                    lower,
                    upper,
                    -1,
                    factor
                ));
                var low = factor.Value * lower;
                var high = factor.Value * upper;
                if (low < long.MinValue || high > long.MaxValue)
                {
                    return false;
                }
                steps.Add(new(
                    add,
                    (long)low,
                    (long)high,
                    n,
                    null
                ));
                low += bounds[n][0].Low;
                high += bounds[n][^1].High;
                if (low < long.MinValue || high > long.MaxValue)
                {
                    return false;
                }
                lower = (long)low;
                upper = (long)high;

                return true;
            }
        }

        private void EmitCursorPolynomial(CursorPolynomial plan, int[] inputs, int suffix)
        {
            int destination = suffix == 0 ? inputs[0] : 0;
            int source = inputs[0];
            var at = location;
            for (int i = 0; i < plan.Steps.Length; i++)
            {
                var step = plan.Steps[i];
                int live = Math.Max(suffix, Math.Max(source, 1));
                foreach (var pending in plan.Steps.Skip(i))
                {
                    if (pending.Column >= 0)
                    {
                        live = Math.Max(live, inputs[pending.Column]);
                    }
                }
                EmitAccumulatorOperation(
                    step.Operation,
                    live + 1,
                    () =>
                {
                    owner.EmitTypedRegister(
                        source,
                        NumberTypeBits,
                        step.Low,
                        step.High
                    );
                    if (step.Literal is { } literal)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        var bands = plan.Columns[step.Column];
                        owner.EmitTypedRegister(
                            inputs[step.Column],
                            NumberTypeBits,
                            bands[0].Low,
                            bands[^1].High
                        );
                    }
                },
                    destination,
                    ref at
                );
                source = destination;
            }
            EmitCursorTuple(destination, suffix);
        }

        private sealed record CursorLookup(
            Expr.Call Call,
            long Lower,
            long Upper,
            long Minimum,
            Term Error
        );

        private CursorLookup? ReadCursorLookup(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable at
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call read, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable result], Body: Expr.Tuple tuple,
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Greater, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer threshold }
                            }
                        },
                        { Guard: null, Patterns: [var other], Body: var invalid }
                        ]
                    }
                } || !DistinctBindings(
                    key,
                    rest,
                    at,
                    result
                ) || !IndependentVariables(
                    [other],
                    key,
                    rest,
                    at
                )
                || !MatchesVariables(read.Arguments, key) || !HasOrdinaryClosedTryTarget(read)
                || value.Name != result.Name || !MatchesVariables(
                    tuple.Items,
                    result,
                    rest,
                    at
                )
                || !TryFoldSourceConstant(invalid, out var error) || threshold.Value < long.MinValue || threshold.Value >= long.MaxValue)
            {
                return null;
            }

            long lower = long.MaxValue;
            long upper = long.MinValue;
            foreach (var branch in localFunctions[(read.Function, 1)].Clauses)
            {
                if (branch.Body is not Expr.Literal { Value: Integer number } || number.Value < long.MinValue || number.Value > long.MaxValue)
                {
                    return null;
                }
                lower = Math.Min(lower, (long)number.Value);
                upper = Math.Max(upper, (long)number.Value);
            }

            return lower <= upper ? new(
                read,
                lower,
                upper,
                (long)threshold.Value + 1,
                error
            ) : null;
        }

        private void EmitCursorLookup(CursorLookup plan)
        {
            int error = Label();
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(plan.Call, location);
            owner.Op(IsGreaterOrEqual, LabelTag, error);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                plan.Lower,
                plan.Upper
            );
            owner.LiteralOperand(Term.I(plan.Minimum));
            EmitCursorTuple(0, 0, true);
            Mark(error);
            owner.EmitConstant(plan.Error, 0);
            owner.EmitFrameReturn(2);
        }

        private sealed record MarkedCursor(
            Integer Key,
            Integer? Start,
            Expr.Call? Call,
            Term? Seed,
            CursorPolynomial Arithmetic,
            Term? Invalid
        );

        private MarkedCursor? ReadMarkedCursor(Clause first, Clause? more)
        {
            if (first is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer tag }, var second], Tail: Erlang.Pattern.Variable suffix },
                        Erlang.Pattern.Variable position
                    ]
                })
            {
                return null;
            }
            if (more is null)
            {
                if (second is not Erlang.Pattern.Variable value || first.Body is not Expr.If
                    {
                        Clauses: [
                        { Guard: { } test, Body: var ok },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var rejected }
                        ]
                    }
                    || ReadCursorPolynomial(
                        test,
                        [value],
                        suffix,
                        position,
                        ok
                    ) is not { } single
                    || single.Columns[0].Length != 1 || !TryFoldSourceConstant(rejected, out var error))
                {
                    return null;
                }

                return new(
                    tag,
                    null,
                    null,
                    null,
                    single,
                    error
                );
            }

            if (second is not Erlang.Pattern.Literal { Value: Integer delimiter } || !DistinctBindings(suffix, position)
                || first.Body is not Expr.Call { Arguments: [Expr.Variable rest, Expr.Variable end, var seed] } read
                || !HasOrdinaryClosedTryTarget(read) || rest.Name != suffix.Name || end.Name != position.Name
                || !TryFoldSourceConstant(seed, out var initial)
                || more is not
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer same }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable index]
                }
                || !same.Equals(tag) || ReadCursorPolynomial(
                    more.Guard,
                    [a, b],
                    tail,
                    index,
                    more.Body
                ) is not { } pair)
            {
                return null;
            }

            return new(
                tag,
                delimiter,
                read,
                initial,
                pair,
                null
            );
        }

        private void EmitMarkedCursor(MarkedCursor item, int alternate)
        {
            owner.EmitNonemptyList(0, alternate);
            if (item.Call is not { } call)
            {
                int invalid = Label();
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                var interval = item.Arithmetic.Columns[0][0];
                EmitCursorInterval(2, (interval.Low, interval.High), invalid);
                EmitCursorPolynomial(item.Arithmetic, [2], 0);
                Mark(invalid);
                owner.EmitLiteralReturn(item.Invalid!);

                return;
            }

            int arithmetic = Label();
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.Op(ExactEqualTest, LabelTag, arithmetic);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(item.Start!);
            owner.EmitConstant(item.Seed!, 2);
            owner.MoveToX0(XRegisterTag, 4);
            EmitRegisterTailTarget(call, 3);
            Mark(arithmetic);
            owner.EmitNonemptyList(4, alternate);
            owner.EmitListParts(
                4,
                XRegisterTag,
                5,
                XRegisterTag,
                4
            );
            EmitCursorUnion(
                3,
                item.Arithmetic.Columns[0],
                alternate,
                alternate
            );
            EmitCursorUnion(
                5,
                item.Arithmetic.Columns[1],
                alternate,
                alternate
            );
            EmitCursorPolynomial(item.Arithmetic, [3, 5], 4);
        }

        private bool TryEmitCursorPolynomial(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 6
                || function.Clauses[^1] is not { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: var missing }
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(missing, out var absent)
                || ReadCursorLookup(function.Clauses[^2]) is not { } lookup)
            {
                return false;
            }

            var runs = new List<CursorPolynomial>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: { } guard, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable, ..], Tail: Erlang.Pattern.Variable suffix } list, Erlang.Pattern.Variable initial
                        ]
                    })
                {
                    break;
                }
                if (list.Items.Count * 2 >= FirstReservedXRegister || list.Items.Any(item => item is not Erlang.Pattern.Variable)
                    || ReadCursorPolynomial(
                        guard,
                        list.Items.Cast<Erlang.Pattern.Variable>().ToArray(),
                        suffix,
                        initial,
                        row.Body
                    )
                        is not { } polynomial || polynomial.Columns.Any(ranges => ranges.Length != 1))
                {
                    return false;
                }
                runs.Add(polynomial);
            }

            int width = runs.Count;
            if (width < 2 || runs[^1].Columns.Length != 1)
            {
                return false;
            }
            // A failed later digit can discard longer rows only when the same
            // column in every shorter surviving row has the same guard.
            for (int i = 0; i < width - 1; i++)
            {
                var current = runs[i].Columns;
                var shorter = runs[i + 1].Columns;
                if (current.Length != width - i || shorter.Length + 1 != current.Length
                    || current[0][0].Low != shorter[0][0].Low || current[0][0].High > shorter[0][0].High
                    || current.Skip(1).Take(shorter.Length - 1).Where((bounds, k) => bounds[0] != shorter[k + 1][0]).Any())
                {
                    return false;
                }
            }

            var marked = new SortedDictionary<Integer, MarkedCursor>(Comparer<Integer>.Create((x, y) => x.Value.CompareTo(y.Value)));
            int limit = function.Clauses.Count - 2;
            for (int i = width; i < limit; i++)
            {
                var row = function.Clauses[i];
                bool pair = row.Patterns[0] is Erlang.Pattern.List { Items: [_, Erlang.Pattern.Literal] };
                if (pair && i + 1 >= limit || ReadMarkedCursor(row, pair ? function.Clauses[++i] : null) is not { } item
                    || item.Key.Value <= runs[^1].Columns[0][0].High || !marked.TryAdd(item.Key, item))
                {
                    return false;
                }
            }
            if (marked.Count < 2)
            {
                return false;
            }

            int empty = Label();
            int fallback = Label();
            int dispatch = Label();
            int[] begin = Enumerable.Range(0, width).Select(_ => Label()).ToArray();
            int[] upper = Enumerable.Range(0, width).Select(_ => Label()).ToArray();
            int[] inputs = Enumerable.Range(0, width).Select(i => i == 0 ? 2 : i * 2 + 1).ToArray();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            for (int digit = 1; digit < width; digit++)
            {
                int source = digit == 1 ? 0 : 2 * digit;
                owner.EmitNonemptyList(source, begin[width - digit]);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    inputs[digit],
                    XRegisterTag,
                    2 * digit + 2
                );
            }

            for (int i = 0; i < width; i++)
            {
                var run = runs[i];
                var first = run.Columns[0][0];
                if (i > 0)
                {
                    Mark(begin[i]);
                }
                EmitBandLower(2, first, fallback);
                if (i > 0 && runs[i - 1].Columns[0][0].High < runs[^1].Columns[0][0].High)
                {
                    Mark(upper[i]);
                }
                int miss = first.High == runs[^1].Columns[0][0].High ? dispatch : upper[i + 1];
                EmitBandUpper(
                    2,
                    first,
                    miss,
                    false
                );
                for (int j = 1; j < run.Columns.Length; j++)
                {
                    var test = run.Columns[j][0];
                    EmitCursorInterval(inputs[j], (test.Low, test.High), begin[width - j]);
                }
                EmitCursorPolynomial(run, inputs, run.Columns.Length == 1 ? 0 : run.Columns.Length * 2);
            }

            Mark(dispatch);
            var arms = marked.Values.Reverse().Select(arm => (arm, Entry: Label())).ToArray();
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(2, AnyTypeBits, lower: runs[^1].Columns[0][0].High);
            owner.EmitMembershipSelectTable(fallback, arms.Reverse().Select(p => ((Term)p.arm.Key, p.Entry)).ToArray());
            foreach (var (arm, entry) in arms)
            {
                Mark(entry);
                EmitMarkedCursor(arm, fallback);
            }
            Mark(fallback);
            EmitCursorLookup(lookup);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(absent);

            return true;
        }
    }
}
