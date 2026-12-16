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
