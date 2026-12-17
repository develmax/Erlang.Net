using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ScaledInput(
            Expr.Call Measure,
            Expr.Binary Product,
            Integer Factor,
            long Minimum,
            Expr.Call Target,
            bool Counted
        );

        private sealed record CountedInput(
            Expr.Call Item,
            Expr.Call Bind,
            Term Value,
            Expr.Binary Decrease,
            Integer Step,
            Expr.Call Recur
        );

        private sealed record ConditionalInput(
            Expr.Call Probe,
            Term Expected,
            Expr.Call Effect,
            Term[] Arguments,
            Expr.Call Produce
        );

        private sealed record ResetInput(ConditionalInput Input, Integer Initial, Expr.Call Target);

        // Only prove facts about successful returns. A recursive measure
        // can add more nonnegative terms. It cannot establish its own
        // result type without a returning base arm.
        private bool HasNonnegativeMeasure(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            var root = localFunctions[(call.Function, call.Arguments.Count)];
            bool seed = false;
            foreach (var row in root.Clauses)
            {
                if (IsMeasure(row.Body))
                {
                    seed = true;
                }
                else if (row.Body is not Expr.Binary { Operator: ErlangOperators.Plus, Left: var left, Right: Expr.Call tail }
                    || !IsMeasure(left) || !HasOrdinaryClosedTryTarget(tail)
                    || tail.Function != root.Name || tail.Arguments.Count != root.Arity)
                {
                    return false;
                }
            }

            return seed;

            bool IsMeasure(Expr expr) => expr is Expr.Call
            {
                Arguments.Count: 1, Function: AutoImportNames.MapSize or AutoImportNames.Length
                    or AutoImportNames.ByteSize or AutoImportNames.BitSize
            } size && !size.DynamicRemote && owner.ResolvesErlangBif(size)
                || expr is Expr.Literal { Value: Integer value } && value.Value >= 0;
        }

        private ScaledInput? ReadScaledInput(FunctionDefinition function)
        {
            if (function.Arity is not (2 or 3) || function.Clauses is not [{ Body: Expr.Sequence sequence } row]
                || row.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || sequence.Items is not [.., Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result,
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.Max,
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Multiply, Left: Expr.Call measure,
                            Right: Expr.Literal { Value: Integer factor }
                        } product, var floor]
                    } max
                }, Expr.Call target]
                || sequence.Items.SkipLast(2).Any(e => e is not Expr.Literal)
                || max.DynamicRemote || !owner.ResolvesErlangBif(max) || factor.Value <= 0
                || !ReadBound(floor, out long minimum) || minimum <= 0
                || !IndependentVariables(row.Patterns, result) || IsWildcard(result)
                || !MatchesVariables(measure.Arguments, (Erlang.Pattern.Variable)row.Patterns[^1])
                || !HasNonnegativeMeasure(measure) || !HasOrdinaryClosedTryTarget(target))
            {
                return null;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (function.Arity == 2
                ? row.Guard is not null || !MatchesVariables(
                    target.Arguments,
                    result,
                    args[0],
                    args[1]
                )
                : row.Guard is not Expr.Call guard || !IsTypeCheck(guard, AutoImportNames.IsInteger, args[0].Name)
                    || target.Arguments is not [Expr.Variable count, var initial, ..] || target.Arguments.Count != 5
                    || count.Name != args[0].Name || !TryFoldSourceConstant(initial, out var empty) || empty is not Nil
                    || !MatchesVariables(
                        target.Arguments.Skip(2).ToArray(),
                        result,
                        args[1],
                        args[2]
                    ))
            {
                return null;
            }

            return new(
                measure,
                product,
                factor,
                minimum,
                target,
                function.Arity == 3
            );
        }

        private CountedInput? ReadCountedInput(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable count, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable bound,
                        Erlang.Pattern.Variable transform, Erlang.Pattern.Variable state],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer stop }
                    },
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable item, Value: Expr.Call get },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated,
                            Value: Expr.Call { Arguments: [Expr.Variable key, var middle, Expr.Variable old] } bind
                        },
                            Expr.Call
                        {
                            Arguments: [
                                    Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable n, Right: Expr.Literal { Value: Integer step }
                            } decrease,
                                    Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail }, ..]
                        } recur]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer zero }, Erlang.Pattern.Variable list, ..],
                    Body: Expr.Variable returned
                } last]
                || !DistinctBindings(
                    count,
                    acc,
                    bound,
                    transform,
                    state,
                    item,
                    updated
                )
                || stop.Value != 0 || zero.Value != 0 || step.Value <= 0
                || tested.Name != count.Name || n.Name != count.Name || IsWildcard(list) || returned.Name != list.Name
                || !IndependentVariables(last.Patterns.Skip(1)) || !MatchesVariables(
                    get.Arguments,
                    bound,
                    transform,
                    state
                )
                || key.Name != item.Name || old.Name != state.Name || !TryFoldSourceConstant(middle, out var value)
                || head.Name != item.Name || tail.Name != acc.Name || recur.Function != function.Name
                || !MatchesVariables(
                    recur.Arguments.Skip(2).ToArray(),
                    bound,
                    transform,
                    updated
                )
                || !HasOrdinaryClosedTryTarget(get) || !BindColumnCall(ref bind) || !HasOrdinaryClosedTryTarget(recur))
            {
                return null;
            }

            return new(
                get,
                bind,
                value,
                decrease,
                step,
                recur
            );
        }

        // The discarded result of a case does not make its scrutinee
        // or its selected effect discardable. Evaluate each exactly once
        // on its original path, before producing the first argument.
        private ConditionalInput? ReadConditionalInput(Expr expression, Erlang.Pattern.Variable argument)
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                        Expr.Case
                    {
                        Value: Expr.Call { Arguments: [] } probe, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal expected], Body: Expr.Sequence
                            {
                                Items: [Expr.Match { Pattern: var discarded, Value: Expr.Call effect }, Expr.Literal]
                            }
                        },
                        { Guard: null, Patterns: [var other], Body: Expr.Literal }]
                    },
                        Expr.Call produce]
                }
                || !IsWildcard(other) || !IsWildcard(discarded) || !MatchesVariables(produce.Arguments, argument)
                || !BindColumnCall(ref probe) || !BindColumnCall(ref effect) || !BindColumnCall(ref produce))
            {
                return null;
            }

            var arguments = new List<Term>();
            foreach (var operand in effect.Arguments)
            {
                if (!TryFoldSourceConstant(operand, out var literal))
                {
                    return null;
                }

                arguments.Add(literal);
            }

            return new(
                probe,
                expected.Value,
                effect,
                arguments.ToArray(),
                produce
            );
        }

        private ResetInput? ReadResetInput(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable range, Erlang.Pattern.Variable transform, Erlang.Pattern.Variable state],
                    Body: Expr.Call
                    {
                        Arguments: [var expression, Expr.Variable bound, Expr.Literal { Value: Integer initial }, ..]
                    } target
                }] || !DistinctBindings(range, transform, state) || bound.Name != range.Name || initial.Value < 0
                || !MatchesVariables(target.Arguments.Skip(3).ToArray(), transform, state)
                || ReadConditionalInput(expression, range) is not { } input || !HasOrdinaryClosedTryTarget(target))
            {
                return null;
            }

            return new(input, initial, target);
        }

        // A counted loop receives integers only through guarded entries
        // or the subtraction backedge. Its invariant bound is the minimum
        // over every external seed, with no exports or escaping references.
        private long? ReadCountedMinimum(FunctionDefinition function, CountedInput plan)
        {
            long? lower = null;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, plan.Recur))
                    {
                        return true;
                    }
                    if (ReadScaledInput(caller) is not { Counted: true } scaled || !ReferenceEquals(scaled.Target, site))
                    {
                        return false;
                    }

                    lower = lower is long prior ? Math.Min(prior, scaled.Minimum) : scaled.Minimum;

                    return true;
                }
            ))
            {
                return null;
            }

            return lower;
        }

        private sealed record BoundedRetry(
            Expr.Apply Transform,
            Expr.Call Test,
            ConditionalInput Next,
            Expr.Binary Increment,
            Integer Step,
            Expr.Call Continue,
            Expr.Binary Product,
            Integer Scale,
            ConditionalInput Restart,
            Integer Initial,
            Expr.Call Reset,
            long Minimum,
            long Last
        );

        private BoundedRetry? ReadBoundedRetry(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable range, Erlang.Pattern.Variable count,
                        Erlang.Pattern.Variable transform, Erlang.Pattern.Variable state],
                    Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable checkedCount, Right: var limit },
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable item,
                            Value: Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Variable first] } apply
                        },
                            Expr.Case { Value: Expr.Call test } choice]
                    }
                },
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.Variable old, _, Erlang.Pattern.Variable map, Erlang.Pattern.Variable original],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable enlarged,
                            Value: Expr.Call
                            {
                                Function: AutoImportNames.Trunc, Arguments: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply, Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer factor }
                                } product]
                            } trunc
                        }, Expr.Call
                        {
                            Arguments: [var restart, Expr.Variable forwarded, Expr.Literal { Value: Integer initial }, ..]
                        } reset]
                    } slow
                } fallback]
                || !DistinctBindings(
                    input,
                    range,
                    count,
                    transform,
                    state,
                    item
                )
                || checkedCount.Name != count.Name || !ReadBound(limit, out long stop) || stop <= 0
                || first.Name != input.Name || callback.Name != transform.Name || !MatchesVariables(test.Arguments, item, state)
                || !HasOrdinaryClosedTryTarget(test) || !HasBooleanExit(test, []) || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Call
                {
                    Arguments: [var next, Expr.Variable kept, Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable counter, Right: Expr.Literal { Value: Integer step }
                    } increment, ..]
                } recur
                || kept.Name != range.Name || counter.Name != count.Name || step.Value <= 0
                || !MatchesVariables(recur.Arguments.Skip(3).ToArray(), transform, state)
                || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur)
                || ReadConditionalInput(next, range) is not { } onRetry
                || !IndependentVariables(fallback.Patterns, enlarged) || !DistinctBindings(
                    old,
                    map,
                    original,
                    enlarged
                )
                || slow.Items.SkipLast(2).Any(e => e is not Expr.Literal)
                || previous.Name != old.Name || forwarded.Name != enlarged.Name || trunc.DynamicRemote || !owner.ResolvesErlangBif(trunc)
                || factor.Value < 1 || initial.Value < 0 || initial.Value >= stop
                || !MatchesVariables(reset.Arguments.Skip(3).ToArray(), map, original)
                || reset.Function != function.Name || !HasOrdinaryClosedTryTarget(reset)
                || ReadConditionalInput(restart, enlarged) is not { } onReset)
            {
                return null;
            }

            if (no is Expr.Sequence { Items.Count: > 0 } sequence && sequence.Items.SkipLast(1).All(e => e is Expr.Literal))
            {
                no = sequence.Items[^1];
            }

            if (no is not Expr.Variable returned || returned.Name != item.Name)
            {
                return null;
            }

            // The scaled entry supplies a positive integer. Retry preserves
            // it and reset multiplies it by a positive integer, so trunc/1
            // is an identity even beyond the small-integer representation.
            long? minimum = null;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, recur) || ReferenceEquals(site, reset))
                    {
                        return true;
                    }

                    return ReadResetInput(caller) is { } seed && ReferenceEquals(seed.Target, site)
                        && HasOnlyLocalCalls(
                            caller,
                            caller.Arity,
                            (origin, outer) =>
                        {
                            long? bound = ReadScaledInput(origin) is { Counted: false } scaled && ReferenceEquals(scaled.Target, outer)
                                ? scaled.Minimum : ReadCountedInput(origin) is { } batch && ReferenceEquals(batch.Item, outer)
                                ? ReadCountedMinimum(origin, batch) : null;
                            if (bound is not long floor)
                            {
                                return false;
                            }

                            minimum = minimum is long prior ? Math.Min(prior, floor) : floor;

                            return true;
                        }
                        );
                }
            ) || minimum is not long lower)
            {
                return null;
            }

            return new(
                apply,
                test,
                onRetry,
                increment,
                step,
                recur,
                product,
                factor,
                onReset,
                initial,
                reset,
                lower,
                stop - 1
            );
        }

        private bool TryEmitScaledInputs(FunctionDefinition function, int failure)
        {
            if (function.Arity is not (2 or 3 or 5) || !CanEmitClosedTryTuple(function))
            {
                return false;
            }
            if (ReadScaledInput(function) is { } entry)
            {
                if (entry.Counted)
                {
                    owner.Op(IsInteger, LabelTag, failure);
                    owner.Operand(XRegisterTag, 0);
                }

                EmitBranchFrame(function.Arity, 0);
                owner.MoveToX0(XRegisterTag, function.Arity - 1);
                var at = EmitBranchCall(entry.Measure, location);
                owner.EmitArithmeticLine(entry.Product.SourceLine, ref at);
                EmitCheckedArithmetic(entry.Product.Operator, 1);
                owner.EmitTypedRegister(0, IntegerTypeBits, lower: 0);
                owner.LiteralOperand(entry.Factor);
                owner.Operand(XRegisterTag, 0);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Max, 2));
                owner.EmitTypedRegister(0, IntegerTypeBits, lower: 0);
                owner.LiteralOperand(Term.I(entry.Minimum));
                owner.Operand(XRegisterTag, entry.Counted ? 2 : 0);
                if (entry.Counted)
                {
                    ReloadOutgoingY(1, 3);
                    owner.EmitConstant(Nil.Value, 1);
                    ReloadOutgoingY(0, 4);
                    ReloadOutgoingY(2, 0);
                }
                else
                {
                    ReloadOutgoingY(0, 2);
                    ReloadOutgoingY(1, 1);
                }

                EmitProtectedProjectionTail(entry.Target, function.Arity, at);

                return true;
            }
            if (ReadResetInput(function) is { } seed)
            {
                EmitBranchFrame(3, 0);
                var at = EmitConditionalInput(seed.Input, 2, location);
                ReloadOutgoingY(1, 3);
                owner.EmitConstant(seed.Initial, 2);
                ReloadOutgoingY(0, 4);
                ReloadOutgoingY(2, 1);
                EmitProtectedProjectionTail(seed.Target, 3, at);

                return true;
            }
            if (ReadCountedInput(function) is { } batch && ReadCountedMinimum(function, batch) is not null)
            {
                int stop = Label();
                owner.Op(IsGreaterOrEqual, LabelTag, stop);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.Operand(BeamWire.IntegerTag, 1);
                EmitBranchFrame(5, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                var at = EmitBranchCall(batch.Item, location);
                ReloadOutgoingY(0, 2);
                SaveOutgoingX(0, 0);
                owner.EmitConstant(batch.Value, 1);
                at = EmitBranchCall(batch.Bind, at);
                owner.EmitArithmeticLine(batch.Decrease.SourceLine, ref at);
                EmitCheckedArithmetic(batch.Decrease.Operator, 1);
                owner.EmitTypedRegister(
                    4,
                    IntegerTypeBits,
                    lower: 1,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(batch.Step);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(2, 2);
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    3,
                    2
                );
                ReloadOutgoingY(1, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    4
                );
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(2, 2);
                EmitProtectedProjectionTail(batch.Recur, 5, at);
                Mark(stop);
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.EmitTypedRegister(0, IntegerTypeBits, upper: 0);
                owner.Operand(BeamWire.IntegerTag, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);

                return true;
            }
            if (ReadBoundedRetry(function) is not { } loop)
            {
                return false;
            }

            int slow = Label();
            int done = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, slow);
            owner.LiteralOperand(Term.I(loop.Last));
            owner.EmitTypedRegister(2, IntegerTypeBits, lower: 0);
            EmitFrameAllocation(5, 5);
            EmitFrameInitialization(0, 1);
            for (int column = 4; column > 0; column--)
            {
                SaveOutgoingX(column, 5 - column);
            }

            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitFunctionValueCallOpcode(loop.Transform);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            var previous = location;
            previous = EmitBranchCall(loop.Test, previous);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, done);
            owner.EmitSlotKills([0]);
            previous = EmitConditionalInput(loop.Next, 4, previous);
            owner.EmitArithmeticLine(loop.Increment.SourceLine, ref previous);
            EmitCheckedArithmetic(loop.Increment.Operator, 1);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                loop.Last,
                YRegisterTag
            );
            owner.LiteralOperand(loop.Step);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(1, 4);
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(4, 1);
            EmitProtectedProjectionTail(loop.Continue, 5, previous);
            Mark(done);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(5);
            Mark(slow);
            previous = location;
            owner.EmitArithmeticLine(loop.Product.SourceLine, ref previous);
            EmitCheckedArithmetic(loop.Product.Operator, 5);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: loop.Minimum);
            owner.LiteralOperand(loop.Scale);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(5, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(3, 2);
            previous = EmitConditionalInput(loop.Restart, 0, previous);
            ReloadOutgoingY(2, 3);
            owner.EmitConstant(loop.Initial, 2);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 4);
            EmitProtectedProjectionTail(loop.Reset, 3, previous);

            return true;
        }

        private BeamSourceLocation EmitConditionalInput(ConditionalInput input, int range, BeamSourceLocation previous)
        {
            int ready = Label();
            var at = EmitBranchCall(input.Probe, previous);
            EmitColumnComparison(0, input.Expected, ready);
            for (int i = input.Arguments.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(input.Arguments[i], i);
            }

            at = EmitBranchCall(input.Effect, at);
            Mark(ready);
            ReloadOutgoingY(range, 0);

            return EmitBranchCall(input.Produce, at);
        }
    }
}
