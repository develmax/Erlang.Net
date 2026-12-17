using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PendingPairLoop(
            Expr.Binary Difference,
            Expr.Call Take,
            Expr.Call Add,
            Expr.Call Applied,
            Expr.Call Deferred
        );

        // The input is consumed one cell at a time. One arm advances
        // the external state, the other prepends a fresh pair. At the
        // empty input, the first result is precisely that accumulator.
        private PendingPairLoop? ReadPendingPairLoop(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }],
                        Tail: Erlang.Pattern.Variable rest
                    },
                        Erlang.Pattern.Variable state, Erlang.Pattern.Variable acc,
                        Erlang.Pattern.Variable removed, Erlang.Pattern.Variable context],
                    Body: Expr.Case
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.SubtractList, Left: Expr.Variable list, Right: Expr.Variable drop
                        } difference,
                        Clauses: [
                        {
                            Guard: null, Patterns: [var nil], Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable request, Value: Expr.Call take },
                                        Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call add },
                                        Expr.Call applied]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable pending],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable updated, Value: Expr.List
                                    {
                                        Items: [Expr.Tuple pair], Tail: Expr.Variable previous
                                    }
                                },
                                        Expr.Call deferred]
                            }
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable last, Erlang.Pattern.Variable all, ..],
                    Body: Expr.Tuple result
                } terminal]
                || !IsEmptyListPattern(nil) || !IsEmptyListPattern(empty)
                || !DistinctBindings(last, all) || !IndependentVariables(terminal.Patterns.Skip(3), last, all)
                || !MatchesVariables(result.Items, all, last)
                || !DistinctBindings(
                    key,
                    value,
                    rest,
                    state,
                    acc,
                    removed,
                    context,
                    request,
                    next
                )
                || !DistinctBindings(
                    key,
                    value,
                    rest,
                    state,
                    acc,
                    removed,
                    context,
                    pending,
                    updated
                )
                || list.Name != value.Name || drop.Name != removed.Name || previous.Name != acc.Name
                || !MatchesVariables(pair.Items, key, pending)
                || !MatchesVariables(take.Arguments, key, context) || !BindColumnCall(ref take)
                || !MatchesVariables(
                    add.Arguments,
                    request,
                    key,
                    state
                ) || !BindColumnCall(ref add)
                || !MatchesVariables(
                    applied.Arguments,
                    rest,
                    next,
                    acc,
                    removed,
                    context
                )
                || !MatchesVariables(
                    deferred.Arguments,
                    rest,
                    state,
                    updated,
                    removed,
                    context
                )
                || applied.Function != function.Name || !HasOrdinaryClosedTryTarget(applied)
                || deferred.Function != function.Name || !HasOrdinaryClosedTryTarget(deferred))
            {
                return null;
            }

            return new(
                difference,
                take,
                add,
                applied,
                deferred
            );
        }

        private bool TryEmitPendingPairLoop(FunctionDefinition function)
        {
            if (ReadPendingPairLoop(function) is not { } plan || !HasOnlyPairLoopInputs(function, plan))
            {
                return false;
            }

            int deferred = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(5, 6);
            for (int i = 4; i > 0; i--)
            {
                SaveOutgoingX(i, 6 - i);
            }

            // Keep the pair itself across the subtraction. Its key
            // replaces the last reference to the pair after that call.
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(
                1,
                1,
                0,
                YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = location;
            owner.EmitArithmeticLine(plan.Difference.SourceLine, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.SubtractList, 2);
            EmitSavedTupleField(
                YRegisterTag,
                1,
                0,
                1
            );
            owner.Op(IsNil, LabelTag, deferred);
            owner.EmitTypedRegister(0, ProperListTypeBits);

            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(plan.Take, at);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(5, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                5
            );
            EmitRangeTrim(2, 4);
            at = EmitBranchCall(plan.Add, at);
            owner.EmitOrderedTailMoves([(1, 0)], [], [(0, 3), (2, 2), (3, 1), (4, 0)]);
            EmitProtectedProjectionTail(plan.Applied, 4, at);

            Mark(deferred);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                4,
                2
            );
            owner.EmitOrderedTailMoves([], [], [(0, 0), (1, 5), (3, 3), (4, 2)]);
            EmitProtectedProjectionTail(plan.Deferred, 6, location);

            Mark(empty);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private sealed record PairCycle(
            EntryCall Empty,
            Expr.Call Scan,
            Expr.Call Inspect,
            Expr.Call Advance,
            Expr.Call Reject
        );

        private PairCycle? ReadPairCycle(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable queue, _,
                        Erlang.Pattern.Variable complete, _],
                    Body: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, _] } finish
                } terminal,
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable list, Erlang.Pattern.Variable state, Erlang.Pattern.Variable done,
                        Erlang.Pattern.Variable acc, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable pending, Erlang.Pattern.Variable updated]
                            },
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable input, Expr.Variable original, var seed,
                                        Expr.Variable removed, Expr.Variable option]
                            } scan
                        },
                            Expr.Case
                        {
                            Value: Expr.Call inspect,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                                Erlang.Pattern.Literal { Value: Atom yes }, Erlang.Pattern.Variable item,
                                                Erlang.Pattern.Variable next, Erlang.Pattern.Variable saved]
                                }],
                                Body: Expr.Call
                                {
                                    Arguments: [Expr.Variable carry, Expr.Variable subsequent,
                                                Expr.List { Items: [Expr.Variable head], Tail: null },
                                                Expr.Variable replacement, Expr.Variable mode]
                                } advance
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                                Erlang.Pattern.Literal { Value: Atom no },
                                                Erlang.Pattern.Variable reason, Erlang.Pattern.Variable remaining]
                                }],
                                Body: Expr.Call reject
                            }]
                        }]
                    }
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(queue, complete)
                || !IndependentVariables(terminal.Patterns.Skip(1)) || a.Name != queue.Name || b.Name != complete.Name
                || ReadEntryCall(finish, [VariableScopeNames.Wildcard, queue.Name, VariableScopeNames.Wildcard, complete.Name])
                    is not { Constants: [{ Destination: 2 }], Module: null } end
                || !HasOrdinaryClosedTryTarget(finish)
                || !DistinctBindings(
                    list,
                    state,
                    done,
                    acc,
                    context,
                    pending,
                    updated,
                    item,
                    next,
                    saved
                )
                || !DistinctBindings(
                    list,
                    state,
                    done,
                    acc,
                    context,
                    pending,
                    updated,
                    reason,
                    remaining
                )
                || input.Name != list.Name || original.Name != state.Name || !IsNilExpression(seed)
                || removed.Name != done.Name || option.Name != context.Name || !HasOrdinaryClosedTryTarget(scan)
                || ReadPendingPairLoop(localFunctions[(scan.Function, scan.Arguments.Count)]) is null
                || !MatchesVariables(inspect.Arguments, updated, acc)
                || !HasCompleteResponseAlternatives(inspect, (4, yes), (3, no))
                || !HasOrdinaryClosedTryTarget(advance) || advance.Function != function.Name
                || carry.Name != pending.Name || subsequent.Name != next.Name || head.Name != item.Name
                || replacement.Name != saved.Name || mode.Name != context.Name
                || !MatchesVariables(
                    reject.Arguments,
                    remaining,
                    acc,
                    reason
                ) || !HasOrdinaryClosedTryTarget(reject))
            {
                return null;
            }

            return new(
                end,
                scan,
                inspect,
                advance,
                reject
            );
        }

        // The two private loops are mutually dependent for shape, not for
        // control flow. The only seeds are lists of pairs. The scan starts
        // with [], recurs on a tail, and prepends only pairs. Its first
        // result is therefore a new list of pairs for the next iteration.
        private static bool IsPairSpineSeed(Expr value) =>
            value is Expr.Call
            {
                Module: MapModuleNames.Module, Function: MapModuleNames.ToList, DynamicRemote: false, Arguments.Count: 1
            } || value is Expr.List { Tail: null } literal && literal.Items.All(item => item is Expr.Tuple { Items.Count: 2 });

        private bool HasPairCycleInputs(FunctionDefinition function, PairCycle loop)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, site) =>
                {
                    if (ReferenceEquals(site, loop.Advance))
                    {
                        return true;
                    }

                    if (!IsPairSpineSeed(site.Arguments[0]))
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) && seeded;
        }

        private bool HasOnlyPairLoopInputs(FunctionDefinition function, PendingPairLoop loop)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, loop.Applied) || ReferenceEquals(site, loop.Deferred))
                    {
                        return true;
                    }

                    if (!IsPairSpineSeed(site.Arguments[0]) && (ReadPairCycle(caller) is not { } cycle
                        || !ReferenceEquals(cycle.Scan, site) || !HasPairCycleInputs(caller, cycle)))
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) && seeded;
        }

        private bool TryEmitPairCycle(FunctionDefinition function)
        {
            if (ReadPairCycle(function) is not { } loop || !HasPairCycleInputs(function, loop))
            {
                return false;
            }

            int scan = Label();
            int advance = Label();
            int reject = Label();
            int invalid = Label();
            owner.Op(IsNil, LabelTag, scan);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            EmitRegisterTailCall(loop.Empty);

            Mark(scan);
            EmitFrameAllocation(5, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(3, 2);
            owner.EmitOrderedTailMoves([(3, 2)], [(2, Nil.Value)]);
            var at = EmitBranchCall(loop.Scan, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                0
            );
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(2, 1);
            at = EmitBranchCall(loop.Inspect, at);
            owner.EmitKnownTupleArities(invalid, [(3, reject), (4, advance)]);
            Mark(advance);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                2
            );
            owner.EmitTuplePart(0, 2, 1);
            owner.EmitTuplePart(0, 3, 3);
            ReloadOutgoingY(1, 4);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(loop.Advance, 3, at);

            Mark(reject);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            ReloadOutgoingY(2, 1);
            EmitProtectedProjectionTail(loop.Reject, 3, at);
            Mark(invalid);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
