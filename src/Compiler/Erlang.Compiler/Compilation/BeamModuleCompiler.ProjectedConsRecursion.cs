using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitStrictPairMapper(FunctionDefinition function)
        {
            if (!function.IsStrictRecursiveListMapper || function.Arity != 1
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [
                    Pattern.List { Items: [Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable b] }], Tail: Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.Call { Module: null, DynamicRemote: false } call],
                        Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable remaining] } recur
                    }
                }
                || !DistinctBindings(a, b, tail) || !MatchesVariables(call.Arguments, a, b) || !entries.ContainsKey((call.Function, 2))
                || remaining.Name != tail.Name || recur.Function != function.Name
                || !HasOnlyLocalCalls(
                    function,
                    1,
                    (caller, edge) => ReferenceEquals(edge, recur)
                    || ReadRangeWindow(caller) is { } window && ReferenceEquals(window.Map, edge)
                    && localFunctions.TryGetValue((window.Transform.Function, 5), out var loop)
                    && !owner.IsDeclaredNative((loop.Name, 5)) && ReadPairTraversal(loop) is not null
                ))
            {
                return false;
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(1, 1);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Call(null, call.Function, 2);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            Call(null, recur.Function, 1);
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(empty);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record PairVisit(
            Expr.Call Call,
            Expr.Call Tail,
            Expr.Call? Measure,
            Expr.Binary? Add
        );

        private sealed record PairExpansion(Expr.Call Plain, Expr.Call Marked, Expr.Unary Negate);

        private sealed record PairTraversal(
            PairVisit First,
            PairVisit Second,
            Expr.Call Recursive,
            PairExpansion Expansion
        );

        private PairTraversal? ReadPairTraversal(FunctionDefinition function)
        {
            if (function.Clauses is not [var a, var b,
                {
                    Guard: null, Patterns: [
                    Pattern.List { Items: [AliasPattern alias], Tail: Pattern.Variable rest }, ..],
                    Body: Expr.List { Items: [Expr.Variable forwarded], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }
                } c,
                { Guard: null, Patterns: [var nil, ..], Body: var empty } d]
                || function.Arity != 5 || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(empty, out var done) || done is not Nil
                || !HasUnconditionalParameters(d with { Patterns = d.Patterns.Skip(1).ToArray() })
                || !TryReadPatternAlias(alias, out var pair, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Variable x, Pattern.Variable y] }
                || !HasUnconditionalParameters(c with { Patterns = [x, y, pair, rest, .. c.Patterns.Skip(1)] })
                || pair.Name != forwarded.Name || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, [rest, .. c.Patterns.Skip(1).Cast<Pattern.Variable>()])
                || ReadPairVisit(a, false) is not { } first || ReadPairVisit(b, true) is not { } second
                || first.Tail.Function != second.Tail.Function
                || !localFunctions.TryGetValue((first.Tail.Function, 7), out var continuation)
                || owner.IsDeclaredNative((continuation.Name, 7))
                || ReadPairExpansion(continuation, function.Name) is not { } expansion
                || !HasOnlyLocalCalls(continuation, 7, (_, call) => ReferenceEquals(call, first.Tail) || ReferenceEquals(call, second.Tail)))
            {
                return null;
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                5,
                (caller, call) =>
            {
                if (ReferenceEquals(call, recur) || ReferenceEquals(call, expansion.Plain) || ReferenceEquals(call, expansion.Marked))
                {
                    return true;
                }

                if (ReadRangeWindow(caller) is not { Separator: TupleTerm { Items.Count: 2 } } window
                    || !ReferenceEquals(call, window.Transform))
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            ) || !seeded)
            {
                return null;
            }

            return new(
                first,
                second,
                recur,
                expansion
            );
        }

        private PairVisit? ReadPairVisit(Clause row, bool measured)
        {
            if (row is not
                {
                    Patterns: [Pattern.List { Items: [AliasPattern alias], Tail: Pattern.Variable rest },
                    Pattern.Variable start, Pattern.Variable from, Pattern.Variable end, Pattern.Variable to],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable saved, Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Variable arg, Expr.Variable lower, var upper]
                            } call
                        },
                    Expr.Call { Module: null, DynamicRemote: false } tail]
                    }
                }
                || !TryReadPatternAlias(alias, out var pair, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }
                || !DistinctBindings(
                    rest,
                    pair,
                    key,
                    value,
                    start,
                    from,
                    end,
                    to,
                    saved
                )
                || !MatchesVariables(
                    tail.Arguments,
                    saved,
                    pair,
                    rest,
                    start,
                    from,
                    end,
                    to
                )
                || arg.Name != value.Name || lower.Name != from.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || !ReturnsClosedList(call, []))
            {
                return null;
            }

            if (!measured && row.Guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both
                && Equal(both.Left, key, start) && Equal(both.Right, end, start)
                && upper is Expr.Variable bound && bound.Name == to.Name)
            {
                return new(
                    call,
                    tail,
                    null,
                    null
                );
            }

            if (measured && Equal(row.Guard, key, start) && upper is Expr.Binary
                {
                    Operator: ErlangOperators.Plus,
                    Left: Expr.Call { Arguments: [Expr.Variable text] } measure, Right: Expr.Literal { Value: Integer }
                } add
                && text.Name == value.Name && TryResolveOrdinaryCallTarget(measure, out _))
            {
                return new(
                    call,
                    tail,
                    measure,
                    add
                );
            }

            return null;

            static bool Equal(Expr? guard, Pattern.Variable x, Pattern.Variable y) =>
                guard is Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable a, Right: Expr.Variable b }
                && a.Name == x.Name && b.Name == y.Name;
        }

        private bool ReturnsClosedList(Expr.Call call, HashSet<(string, int)> active)
        {
            var key = (call.Function, call.Arguments.Count);
            if (call.Module is not null || call.DynamicRemote || owner.IsDeclaredNative(key)
                || !localFunctions.TryGetValue(key, out var target))
            {
                return false;
            }

            if (!active.Add(key))
            {
                return true;
            }

            bool valid = target.Clauses.All(row => row.Body switch
            {
                Expr.Literal { Value: Nil } or Expr.List { Tail: null } => true,
                Expr.List { Tail: Expr.Call tail } => ReturnsClosedList(tail, active),
                Expr.Call next => ReturnsClosedList(next, active),
                _ => false
            });
            active.Remove(key);

            return valid;
        }

        private static PairExpansion? ReadPairExpansion(FunctionDefinition function, string loop)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Pattern.Variable item, ..],
                    Body: Expr.List { Items: [Expr.Variable head], Tail: Expr.Call { Module: null, DynamicRemote: false } plain }
                } first,
                {
                    Guard: null, Patterns: [Pattern.Variable text, AliasPattern alias, ..],
                    Body: Expr.List
                    {
                        Items: [Expr.Variable original,
                        Expr.Tuple
                        {
                            Items: [Expr.Unary { Operator: ErlangOperators.Minus, Operand: Expr.Variable number } negate,
                            Expr.Variable second]
                        }], Tail: Expr.Call { Module: null, DynamicRemote: false } marked
                    }
                } next]
                || !IsEmptyListPattern(nil) || !HasUnconditionalParameters(first with { Patterns = first.Patterns.Skip(1).ToArray() })
                || !TryReadPatternAlias(alias, out var pair, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Variable line, var ignored] } || !IsWildcard(ignored)
                || !HasUnconditionalParameters(next with { Patterns = [text, pair, line, .. next.Patterns.Skip(2)] })
                || item.Name != head.Name || original.Name != pair.Name || text.Name != second.Name || number.Name != line.Name
                || plain.Function != loop || marked.Function != loop
                || !MatchesVariables(plain.Arguments, first.Patterns.Skip(2).Cast<Pattern.Variable>().ToArray())
                || !MatchesVariables(marked.Arguments, next.Patterns.Skip(2).Cast<Pattern.Variable>().ToArray()))
            {
                return null;
            }

            return new(plain, marked, negate);
        }

        private bool TryEmitPairTraversal(FunctionDefinition function, int failure)
        {
            if (function.Arity == 7 && function.Clauses[0].Body is Expr.List { Tail: Expr.Call initial }
                && localFunctions.TryGetValue((initial.Function, 5), out var loop)
                && ReadPairTraversal(loop) is { } parent && parent.First.Tail.Function == function.Name)
            {
                EmitPairExpansion(parent.Expansion);

                return true;
            }

            if (function.Arity != 5 || ReadPairTraversal(function) is not { } plan)
            {
                return false;
            }

            int empty = Label();
            int skip = Label();
            int single = Label();
            owner.EmitNonemptyList(0, empty);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 5);
            owner.Operand(XRegisterTag, 6);
            EmitTupleShapeTest(
                XRegisterTag,
                5,
                2,
                failure
            );
            owner.EmitTuplePart(5, 0, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.EmitTuplePart(5, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, single);
            owner.EmitTypedRegister(3, NumberTypeBits);
            owner.EmitTypedRegister(1, NumberTypeBits);
            Branch(plan.First);
            Mark(single);
            Branch(plan.Second);
            Mark(skip);
            EmitFrameAllocation(7, 1);
            SaveOutgoingX(5, 0);
            owner.MoveRegister(
                XRegisterTag,
                6,
                XRegisterTag,
                0
            );
            EmitBranchCall(plan.Recursive, location);
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(empty);
            owner.instructions.WriteByte(Return);

            return true;

            void Branch(PairVisit arm)
            {
                int extra = arm.Measure is null ? 0 : 1;
                EmitFrameAllocation(7, 6 + extra);
                if (extra != 0)
                {
                    SaveOutgoingX(0, 0);
                }

                SaveOutgoingX(5, extra);
                SaveOutgoingX(6, extra + 1);
                for (int i = 1; i <= 4; i++)
                {
                    SaveOutgoingX(5 - i, extra + i + 1);
                }

                var at = location;
                if (arm.Measure is not null && arm.Add is { } add)
                {
                    at = EmitBranchCall(arm.Measure, at);
                    owner.EmitArithmeticLine(add.SourceLine, ref at);
                    EmitCheckedArithmetic(add.Operator, 1);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(((Expr.Literal)add.Right).Value);
                    owner.Operand(XRegisterTag, 2);
                    ReloadOutgoingY(5, 1);
                    ReloadOutgoingY(0, 0);
                    TrimConsumedInput(6);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        2
                    );
                }

                EmitBranchCall(arm.Call, at);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 2);
                for (int slot = 2; slot < 6; slot++)
                {
                    ReloadOutgoingY(slot, 8 - slot);
                }

                EmitTailLocal(owner.LocalCallTarget(arm.Tail.Function, 7, entries[(arm.Tail.Function, 7)]), 7, 6);
            }
        }

        private void EmitPairExpansion(PairExpansion plan)
        {
            int insert = Label();
            owner.Op(IsNil, LabelTag, insert);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            EmitFrameAllocation(7, 1);
            SaveOutgoingX(1, 0);
            Recurse(plan.Plain, location);
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(insert);
            owner.EmitTuplePart(1, 0, 7);
            var at = location;
            owner.EmitArithmeticLine(plan.Negate.SourceLine, ref at);
            EmitUnaryGc(plan.Negate.Operator, 8);
            owner.EmitTypedRegister(7, NumberTypeBits);
            owner.Operand(XRegisterTag, 7);
            EmitFrameAllocation(8, 3);
            SaveOutgoingX(7, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            Recurse(plan.Marked, at);
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(3);

            void Recurse(Expr.Call call, BeamSourceLocation previous)
            {
                for (int i = 1; i < 5; i += 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 2,
                        XRegisterTag,
                        i
                    );
                }

                for (int i = 0; i < 5; i += 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 2,
                        XRegisterTag,
                        i
                    );
                }

                EmitBranchCall(call, previous);
            }
        }

        private static bool IsPositiveIncrement(Expr expression, string input) =>
            expression is Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable variable, Right: Expr.Literal { Value: Integer amount } }
            && variable.Name == input && amount.Value > 0;

        private void EmitCounterStep(
            Expr.Binary step,
            int input,
            int output,
            long? minimum,
            int live
        )
        {
            var previous = location;
            owner.EmitArithmeticLine(step.SourceLine, ref previous);
            EmitCheckedArithmetic(step.Operator, live);
            if (minimum is long lower)
            {
                owner.EmitTypedRegister(input, IntegerTypeBits, lower: lower);
            }
            else
            {
                owner.Operand(XRegisterTag, input);
            }

            owner.LiteralOperand(((Expr.Literal)step.Right).Value);
            owner.Operand(XRegisterTag, output);
        }

        private void EmitLiteralPrepend(Term literal)
        {
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.LiteralOperand(literal), 0, 0);
            owner.EmitFrameReturn();
        }

        private bool TryEmitCounterDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable unused, Pattern.Variable a, Pattern.Variable b], Guard: Expr.Binary
                    { Operator: ErlangOperators.Less, Left: Expr.Variable end, Right: Expr.Variable start }, Body: Expr.Literal empty
                },
                {
                    Guard: null, Patterns: [Pattern.Variable data, Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable forwarded, Expr.Variable kept, Expr.Binary step] } recur
                },
                {
                    Guard: null, Patterns: [Pattern.Variable x, Pattern.Variable y, Pattern.Variable z],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable p, Expr.Variable q, Expr.Variable r, Expr.Literal seed]
                    } worker
                }]
                || !DistinctBindings(unused, a, b) || end.Name != b.Name || start.Name != a.Name
                || !DistinctBindings(data, first) || second.Name != first.Name || data.Name != forwarded.Name
                || first.Name != kept.Name || !IsPositiveIncrement(step, first.Name) || recur.Function != function.Name
                || !DistinctBindings(x, y, z) || x.Name != p.Name || y.Name != q.Name || z.Name != r.Name
                || !entries.ContainsKey((worker.Function, 4)))
            {
                return false;
            }

            int next = Label();
            int begin = Label();
            owner.Op(IsLess, LabelTag, next);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.EmitLiteralReturn(empty.Value);
            Mark(next);
            owner.Op(ExactEqualTest, LabelTag, begin);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitCounterStep(
                step,
                1,
                2,
                null,
                2
            );
            EmitPreparedTail(recur, location);
            Mark(begin);
            owner.EmitConstant(seed.Value, 3);
            EmitPreparedTail(worker, location);

            return true;
        }

        private sealed record CounterCons(
            Expr.Call Call,
            Expr.Binary Step,
            Term Head,
            Term Done
        );

        private static CounterCons? ReadCounterCons(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable current, Pattern.Variable limit],
                    Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable a, Right: Expr.Variable b },
                    Body: Expr.List
                    {
                        Items: [Expr.Literal item], Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Binary step, Expr.Variable forwarded]
                        } recur
                    }
                },
                { Guard: null, Body: Expr.Literal done } fallback]
                || !HasUnconditionalParameters(fallback) || !DistinctBindings(current, limit)
                || a.Name != current.Name || b.Name != limit.Name || forwarded.Name != limit.Name
                || !IsPositiveIncrement(step, current.Name) || recur.Function != function.Name)
            {
                return null;
            }

            return new(
                recur,
                step,
                item.Value,
                done.Value
            );
        }

        private sealed record CounterArm(
            Expr.Call Call,
            Expr.Binary Step,
            Term Value,
            Term? Key
        );

        private static CounterArm? ReadCounterArm(FunctionDefinition function, Clause clause)
        {
            if (clause is not
                {
                    Patterns: [
                    Pattern.List { Items: [var head], Tail: Pattern.Variable tail }, Pattern.Variable from, Pattern.Variable to, Pattern.Variable counter],
                    Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable a, Right: Expr.Variable b },
                    Body: Expr.List
                    {
                        Items: [Expr.Literal item], Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable next, Expr.Variable x, Expr.Variable y, Expr.Binary step]
                        } recur
                    }
                }
                || !DistinctBindings(
                    tail,
                    from,
                    to,
                    counter
                ) || !IsWildcard(head) && head is not Erlang.Pattern.Literal
                || a.Name != counter.Name || b.Name != from.Name || next.Name != tail.Name || x.Name != from.Name
                || y.Name != to.Name || !IsPositiveIncrement(step, counter.Name) || recur.Function != function.Name)
            {
                return null;
            }

            return new(
                recur,
                step,
                item.Value,
                (head as Pattern.Literal)?.Value
            );
        }

        private bool TryEmitCounterList(FunctionDefinition function)
        {
            if (owner.UsesAutomaticCoreInlining && ReadCounterCons(function) is { } suffix)
            {
                long bound = long.MaxValue;
                bool seeded = false;
                if (!HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, call) =>
                {
                    if (ReferenceEquals(call, suffix.Call))
                    {
                        return true;
                    }

                    if (ReadGuardedCounter(caller) is not { } plan || !ReferenceEquals(plan.Tail, call) || plan.Minimum == long.MaxValue)
                    {
                        return false;
                    }

                    bound = Math.Min(bound, plan.Minimum + 1);
                    seeded = true;

                    return true;
                }
                ) || !seeded)
                {
                    return false;
                }

                EmitCounterSuffix(suffix, bound, false);

                return true;
            }

            if (ReadGuardedCounter(function) is not { } counter
                || !localFunctions.TryGetValue((counter.Tail.Function, 2), out var target)
                || ReadCounterCons(target) is not { } finish || owner.IsDeclaredNative((target.Name, 2))
                || !owner.UsesAutomaticCoreInlining)
            {
                return false;
            }

            int alternative = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.Operand(XRegisterTag, 4);
            owner.LiteralOperand(counter.First.Key!);
            Branch(counter.First, alternative);
            Mark(alternative);
            Branch(counter.Second, done);
            Mark(done);
            EmitCounterSuffix(finish, counter.Minimum, true);

            return true;

            void Branch(CounterArm arm, int next)
            {
                owner.Op(IsLess, LabelTag, next);
                owner.EmitTypedRegister(3, IntegerTypeBits, lower: counter.Minimum);
                owner.Operand(XRegisterTag, 1);
                EmitCounterStep(
                    arm.Step,
                    3,
                    3,
                    counter.Minimum,
                    4
                );
                EmitFrameAllocation(4, 0);
                Call(null, arm.Call.Function, 4);
                EmitLiteralPrepend(arm.Value);
            }
        }

        private (CounterArm First, CounterArm Second, Expr.Call Tail, long Minimum)? ReadGuardedCounter(FunctionDefinition function)
        {
            if (function.Arity != 4 || function.Clauses is not [var a, var b,
                {
                    Guard: null, Patterns: [_, _, Pattern.Variable limit, Pattern.Variable counter],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input, Expr.Variable end] } tail
                } last]
                || !HasUnconditionalParameters(last) || input.Name != counter.Name || end.Name != limit.Name
                || ReadCounterArm(function, a) is not { Key: not null } first || ReadCounterArm(function, b) is not { Key: null } second)
            {
                return null;
            }

            long lower = long.MaxValue;
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                4,
                (_, call) =>
            {
                if (ReferenceEquals(first.Call, call) || ReferenceEquals(second.Call, call))
                {
                    return true;
                }

                if (call.Arguments[3] is not Expr.Literal { Value: Integer initial }
                    || initial.Value < long.MinValue || initial.Value >= long.MaxValue)
                {
                    return false;
                }

                lower = Math.Min(lower, (long)initial.Value);
                seeded = true;

                return true;
            }
            ) || !seeded)
            {
                return null;
            }

            return (first, second, tail, lower);
        }

        private void EmitCounterSuffix(CounterCons suffix, long minimum, bool inlined)
        {
            int done = Label();
            int input = inlined ? 3 : 0;
            owner.Op(IsLess, LabelTag, done);
            owner.EmitTypedRegister(input, IntegerTypeBits, lower: minimum);
            if (inlined)
            {
                owner.Operand(XRegisterTag, 2);
            }
            else
            {
                // The inlined first iteration has already succeeded at N < Limit.
                // Subsequent calls see N+1 or higher. Limit may still be non-numeric.
                owner.EmitTypedRegister(1, AnyTypeBits, lower: minimum - 1);
            }

            EmitCounterStep(
                suffix.Step,
                input,
                0,
                minimum,
                inlined ? 4 : 2
            );
            EmitFrameAllocation(inlined ? 3 : 2, 0);
            if (inlined)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
            }

            Call(null, suffix.Call.Function, 2);
            EmitLiteralPrepend(suffix.Head);
            Mark(done);
            owner.EmitLiteralReturn(suffix.Done);
        }

        private bool TryEmitProjectedConsRecursion(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                { Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple head], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable key] } first,
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ignored], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable nextKey],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable nextRest, Expr.Variable next] } recurse
                },
                    _
                ]
                || !DistinctBindings(tail, key)
                || ignored.Name != VariableScopeNames.Wildcard
                || !DistinctBindings(rest, nextKey)
                || rest.Name != nextRest.Name || nextKey.Name != next.Name
                || recurse.Function != function.Name
                || ReadEntryListReturn(function.Clauses) is not { Input: 0 } exhausted
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            int nonCons = 0;
            var fields = head.Items.Select((pattern, index) => (pattern, index))
                .Where(field => field.pattern is not Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard })
                .ToArray();
            if (first is { Guard: null, Body: Expr.Variable result }
                && fields is [{ pattern: Erlang.Pattern.Variable fieldA }, { pattern: Erlang.Pattern.Variable fieldB }]
                && fieldA.Name != fieldB.Name
                && (fieldA.Name == key.Name && fieldB.Name == result.Name
                    || fieldB.Name == key.Name && fieldA.Name == result.Name)
                && result.Name != tail.Name)
            {
                int fallback = EmitPrefix();
                bool firstMatchesKey = fieldA.Name == key.Name;
                owner.EmitTuplePart(2, fields[firstMatchesKey ? 0 : 1].index, 3);
                owner.Op(ExactEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 3);
                owner.EmitTuplePart(2, fields[firstMatchesKey ? 1 : 0].index, 0);
                owner.instructions.WriteByte(Return);
                EmitRest(fallback);

                return true;
            }

            if (fields is not [{ pattern: Erlang.Pattern.Tuple nested }]
                || nested.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable counter]
                || !DistinctBindings(counter, key, tail)
                || first is not
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual,
                        Left: Expr.Variable testedCounter, Right: Expr.Variable testedKey
                    },
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments:
                            [
                                Expr.Variable recurTail,
                                Expr.Binary
                            {
                                Operator: ErlangOperators.Plus,
                                Left: Expr.Variable incremented, Right: Expr.Literal { Value: Integer step }
                            } addition
                            ]
                    } increment
                }
                || increment.Function != function.Name || recurTail.Name != tail.Name
                || testedCounter.Name != counter.Name || incremented.Name != counter.Name || testedKey.Name != key.Name
                || exhausted is not { Result: 1, Literal: null }
                || step.Value <= 0 || ReadCounterEntryLowerBound(function) is not long lower)
            {
                return false;
            }

            int remaining = EmitPrefix();
            owner.EmitTuplePart(2, fields[0].index, 2);
            EmitDetailRecordTest(
                2,
                nested.Items.Count,
                tag,
                remaining
            );
            owner.EmitTuplePart(2, 1, 2);
            owner.Op(IsGreaterOrEqual, LabelTag, remaining);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTypedRegister(1, NumberTypeBits, lower: lower);

            var previous = location;
            owner.EmitArithmeticLine(addition.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, addition.Operator, 2));
            owner.EmitTypedRegister(2, AnyTypeBits, lower: lower);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            EmitTail();
            EmitRest(remaining);

            return true;

            int EmitPrefix()
            {
                int fallback = Label();
                nonCons = Label();
                owner.EmitNonemptyList(0, nonCons);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                EmitTupleShapeTest(
                    XRegisterTag,
                    2,
                    head.Items.Count,
                    fallback
                );

                return fallback;
            }

            void EmitTail()
            {
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, 2);
                owner.Operand(LabelTag, entry);
            }

            void EmitRest(int fallback)
            {
                Mark(fallback);
                EmitTail();
                EmitEmptyListReturn(
                    exhausted,
                    nonCons,
                    failure,
                    properList: false
                );
            }
        }

        private long? ReadCounterEntryLowerBound(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature))
            {
                return null;
            }

            long? minimum = null;
            foreach (var other in localFunctions.Values)
            {
                foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(other.Clauses).SelectMany(LocalFunctionEntries.Walk))
                {
                    if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                    {
                        return null;
                    }

                    if (other != function
                        && expression is Expr.Call { Module: null, DynamicRemote: false } call
                        && (call.Function, call.Arguments.Count) == signature)
                    {
                        if (call.Arguments[1] is not Expr.Literal { Value: Integer initial }
                            || initial.Value < long.MinValue || initial.Value > long.MaxValue)
                        {
                            return null;
                        }

                        long value = (long)initial.Value;
                        minimum = Math.Min(minimum ?? value, value);
                    }
                }
            }

            return minimum;
        }

        private bool TryEmitSingletonListTupleChain(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: null }],
                    Body: var body
                }]
                || head.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            if (body is Expr.Sequence sequence)
            {
                foreach (Expr expression in sequence.Items.Take(sequence.Items.Count - 1))
                {
                    if (expression is Expr.Literal)
                    {
                        continue;
                    }

                    if (expression is not Expr.Match { Pattern: Erlang.Pattern.Variable bind, Value: var value }
                        || bind.Name == VariableScopeNames.Wildcard || bind.Name == head.Name
                        || !ReadConstant(value, out Term constant) || !constants.TryAdd(bind.Name, constant))
                    {
                        return false;
                    }
                }

                body = sequence.Items[^1];
            }

            var tuples = new List<Term?[]>();
            while (body is Expr.Tuple tuple)
            {
                var operands = new Term?[tuple.Items.Count];
                Expr? dynamic = null;
                for (int index = 0; index < tuple.Items.Count; index++)
                {
                    Expr item = tuple.Items[index];
                    if (ReadConstant(item, out Term constant))
                    {
                        operands[index] = constant;
                    }
                    else if (dynamic is null)
                    {
                        dynamic = item;
                    }
                    else
                    {
                        return false;
                    }
                }

                if (dynamic is null)
                {
                    return false;
                }

                tuples.Add(operands);
                body = dynamic;
            }

            if (tuples.Count < 2 || body is not Expr.Variable result || result.Name != head.Name
                || !tuples.SelectMany(operands => operands).Any(operand => operand is TupleTerm))
            {
                return false;
            }

            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            owner.Op(TestHeap, BeamWire.UnsignedTag, tuples.Sum(operands => operands.Length + 1));
            owner.Operand(BeamWire.UnsignedTag, 2);
            int source = 1;
            for (int index = tuples.Count - 1; index >= 0; index--)
            {
                var operands = tuples[index];
                owner.Op(PutTuple, XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, operands.Length);
                foreach (Term? operand in operands)
                {
                    if (operand is null)
                    {
                        owner.Operand(XRegisterTag, source);
                    }
                    else
                    {
                        owner.LiteralOperand(operand);
                    }
                }

                source = 0;
            }

            owner.instructions.WriteByte(Return);

            return true;

            bool ReadConstant(Expr expression, out Term value)
            {
                return expression is Expr.Variable variable
                    ? constants.TryGetValue(variable.Name, out value!)
                    : AttributeLiteral.TryNormalizeConstant(expression, out value, constants);
            }
        }
    }
}
