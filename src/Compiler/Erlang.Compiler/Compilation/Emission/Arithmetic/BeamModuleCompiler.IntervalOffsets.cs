using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OffsetInterval(
            long Lower,
            long Upper,
            Expr.Binary Subtract,
            Expr.Binary? Add
        );

        private static OffsetInterval[]? ReadOffsetIntervals(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.Clauses.Count < 2)
            {
                return null;
            }

            List<OffsetInterval> intervals = [];
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Variable input],
                        Guard: Expr.Binary { Operator: ErlangOperators.AndAlso } bounds,
                        Body: Expr.Binary result
                    } || IsWildcard(input)
                    || ReadInclusiveListIntegerBound(bounds.Left, input.Name, true) is not long lower
                    || ReadInclusiveListIntegerBound(bounds.Right, input.Name, false) is not long upper
                    || lower < int.MinValue || upper > int.MaxValue || lower >= upper
                    || intervals.Count != 0 && lower <= intervals[^1].Upper)
                {
                    return null;
                }

                Expr.Binary? add = result is { Operator: ErlangOperators.Plus, Right: Expr.Literal { Value: Integer } }
                    ? result : null;
                if ((add?.Left ?? result) is not Expr.Binary
                    {
                        Operator: ErlangOperators.Minus, Left: Expr.Variable value,
                        Right: Expr.Literal { Value: Integer origin }
                    } subtract || origin.Value != lower || input.Name != value.Name)
                {
                    return null;
                }

                intervals.Add(new OffsetInterval(
                    lower,
                    upper,
                    subtract,
                    add
                ));
            }

            return intervals.ToArray();
        }

        private BeamSourceLocation EmitLocatedOperator(Expr.Binary site, BeamSourceLocation previous)
        {
            var current = site.PreprocessorLine > 0
                ? new BeamSourceLocation(site.PreprocessorFile ?? location.File, site.PreprocessorLine)
                : site.SourceLine > 0 ? new BeamSourceLocation(location.File, site.SourceLine) : previous;
            if (current != previous)
            {
                owner.EmitLine(current);
            }

            return current;
        }

        private bool TryEmitOffsetIntervals(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || ReadOffsetIntervals(function) is not { } intervals)
            {
                return false;
            }

            for (int i = 0; i < intervals.Length; i++)
            {
                var band = intervals[i];
                bool last = i + 1 == intervals.Length;
                int next = last ? failure : Label();
                owner.Op(IsGreaterOrEqual, LabelTag, failure);
                if (i == 0)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.EmitTypedRegister(0, AnyTypeBits, lower: intervals[i - 1].Upper);
                }

                owner.LiteralOperand(Term.I(band.Lower));
                owner.Op(IsGreaterOrEqual, LabelTag, next);
                owner.LiteralOperand(Term.I(band.Upper));
                owner.EmitTypedRegister(0, AnyTypeBits, lower: band.Lower);
                var at = EmitLocatedOperator(band.Subtract, default);
                EmitCheckedArithmetic(band.Subtract.Operator, 1);
                owner.EmitTypedRegister(
                    0,
                    NumberTypeBits,
                    band.Lower,
                    band.Upper
                );
                owner.LiteralOperand(Term.I(band.Lower));
                owner.Operand(XRegisterTag, 0);
                if (band.Add is { } add)
                {
                    EmitLocatedOperator(add, at);
                    EmitCheckedArithmetic(add.Operator, 1);
                    owner.EmitTypedRegister(
                        0,
                        NumberTypeBits,
                        0,
                        band.Upper - band.Lower
                    );
                    owner.LiteralOperand(((Expr.Literal)add.Right).Value);
                    owner.Operand(XRegisterTag, 0);
                }

                owner.instructions.WriteByte(Return);
                if (!last)
                {
                    Mark(next);
                }
            }

            return true;
        }

        // Every incoming edge must either construct a closed list, pass an
        // alias of a closed pattern, or complete a length check on this value.
        private bool ProvesPairCursor(FunctionDefinition function, Expr.Call recursive)
        {
            bool seed = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (ReferenceEquals(call, recursive))
                {
                    return true;
                }

                seed = true;
                if (call.Arguments[0] is Expr.List { Tail: null })
                {
                    return true;
                }

                if (call.Arguments[0] is not Expr.Variable variable)
                {
                    return false;
                }

                foreach (var arm in caller.Clauses)
                {
                    if (ReferenceEquals(arm.Body, call) && arm.Patterns is [AliasPattern alias]
                        && TryReadPatternAlias(alias, out var bound, out var shape)
                        && bound.Name == variable.Name && shape is Erlang.Pattern.List { Tail: null })
                    {
                        return true;
                    }

                    if (arm.Body is Expr.Sequence
                        {
                            Items: [
                            Expr.Sequence { Items: [Expr.Match { Value: Expr.Call forced }, ..] }, var next
                        ]
                        }
                        && ReferenceEquals(next, call)
                        && IsDirectStateBif(forced, AutoImportNames.Length, variable.Name))
                    {
                        return true;
                    }

                    if (arm.Body is Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.Call measured, ..] }, var tail] }
                        && ReferenceEquals(tail, call)
                        && IsDirectStateBif(measured, AutoImportNames.Length, variable.Name))
                    {
                        return true;
                    }
                }

                return false;
            }
            ) && seed;
        }

        private bool TryEmitPairedOffsetFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable emptyAcc], Body: Expr.Call empty },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.Call high },
                        Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: Expr.Call low },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable total, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.BitwiseOr, Left: Expr.Variable lowPart, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.ShiftLeft, Left: Expr.Variable highPart, Right: Expr.Literal { Value: Integer bits }
                                } shift
                            } combine
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable remaining, Expr.List
                            {
                                Items: [Expr.Variable combined], Tail: Expr.Variable retained
                            }]
                        } recursive
                    ]
                    }
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable c], Tail: null }, Erlang.Pattern.Variable singleAcc],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call last },
                        Expr.Call { Arguments: [Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable rest }] } finish
                    ]
                    }
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(emptyAcc) || !MatchesVariables(empty.Arguments, emptyAcc)
                || !DistinctBindings(
                    a,
                    b,
                    tail,
                    acc,
                    left,
                    right,
                    total
                ) || !DistinctBindings(c, singleAcc, value)
                || !MatchesVariables(high.Arguments, a) || !MatchesVariables(low.Arguments, b) || !MatchesVariables(last.Arguments, c)
                || !HasOrdinaryClosedTryTarget(high) || !HasOrdinaryClosedTryTarget(low) || !HasOrdinaryClosedTryTarget(last)
                || high.Function != low.Function || high.Function != last.Function
                || ReadOffsetIntervals(localFunctions[(high.Function, 1)]) is null
                || remaining.Name != tail.Name || retained.Name != acc.Name || combined.Name != total.Name
                || lowPart.Name != right.Name || highPart.Name != left.Name || value.Name != item.Name || singleAcc.Name != rest.Name
                || recursive.Function != function.Name || !HasOrdinaryClosedTryTarget(recursive)
                || !BindActionCall(ref empty) || !BindActionCall(ref finish)
                || !ProvesPairCursor(function, recursive))
            {
                return false;
            }

            int singleton = Label();
            int end = Label();
            EmitProjectList(
                0,
                2,
                0,
                end
            );
            owner.EmitNonemptyList(0, singleton);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 2);
            var first = EmitBranchCall(high, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            var second = EmitBranchCall(low, first);
            var at = EmitLocatedOperator(shift, second);
            EmitCheckedArithmetic(shift.Operator, 1);
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(bits);
            owner.Operand(XRegisterTag, 1);
            EmitLocatedOperator(combine, at);
            EmitCheckedArithmetic(combine.Operator, 2);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                2,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(recursive, 3, location);
            Mark(singleton);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 2);
            var mapped = EmitBranchCall(last, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                0,
                0
            );
            EmitProtectedProjectionTail(finish, 1, mapped);
            Mark(end);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(empty, default);

            return true;
        }
    }
}
