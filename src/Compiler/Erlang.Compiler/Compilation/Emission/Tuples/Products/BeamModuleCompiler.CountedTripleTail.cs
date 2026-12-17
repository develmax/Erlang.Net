using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Expr LastBoundValue(Expr body) =>
            body is Expr.Sequence { Items: [.., var last] } ? last : body;

        private long? ReadTripleCountMinimum(Expr.Call site)
        {
            if (!HasOrdinaryClosedTryTarget(site) || !HasFixedTupleCallResult(site, 3))
            {
                return null;
            }

            long? lower = null;
            foreach (var clause in localFunctions[(site.Function, site.Arguments.Count)].Clauses)
            {
                var result = LastBoundValue(clause.Body);
                if (result is Expr.Tuple { Items: [Expr.Literal { Value: Integer initial }, _, _] }
                    && initial.Value.Sign >= 0 && initial.Value <= long.MaxValue)
                {
                    lower = Math.Min(lower ?? long.MaxValue, (long)initial.Value);
                    continue;
                }

                if (result is not Expr.Call { Arguments.Count: > 0 } worker || !HasOrdinaryClosedTryTarget(worker))
                {
                    return null;
                }

                var target = localFunctions[(worker.Function, worker.Arguments.Count)];
                int column = target.Arity - 1;
                var edges = new List<Expr.Call>();
                foreach (var row in target.Clauses)
                {
                    if (row.Patterns[column] is not Erlang.Pattern.Variable count || IsWildcard(count))
                    {
                        return null;
                    }

                    if (LastBoundValue(row.Body) is Expr.Call recur && HasOrdinaryClosedTryTarget(recur)
                        && recur.Function == target.Name && recur.Arguments.Count == target.Arity
                        && ReadKeyedPairArithmetic(recur.Arguments[column], count) is { Operator: ErlangOperators.Plus })
                    {
                        edges.Add(recur);
                    }
                    else if (LastBoundValue(row.Body) is not Expr.Tuple { Items: [var first, _, _] }
                        || !(first is Expr.Variable current && current.Name == count.Name
                            || ReadKeyedPairArithmetic(first, count) is
                            {
                                Operator: ErlangOperators.Plus,
                                Right: Expr.Literal { Value: Integer delta }
                            } && delta.Value.Sign >= 0))
                    {
                        return null;
                    }
                }

                if (ReadIncrementSeeds(target, column, [.. edges]) is not long minimum)
                {
                    return null;
                }

                lower = Math.Min(lower ?? long.MaxValue, minimum);
            }

            return lower;
        }

        private Action? ReadCountedTripleTail(
            Expr producer,
            Expr consumer,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable context,
            params Erlang.Pattern.Variable[] bound
        )
        {
            if (producer is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable count, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                    },
                    Value: Expr.Call convert
                }
                || !MatchesVariables(convert.Arguments, input) || ReadTripleCountMinimum(convert) is not long minimum
                || !IndependentVariables(
                    bound,
                    input,
                    context,
                    count,
                    first,
                    second
                ) || !DistinctBindings(
                    input,
                    context,
                    count,
                    first,
                    second
                )
                || consumer is not Expr.Call { Arguments: [Expr.Variable tag, Expr.List list, var size] } finish
                || tag.Name != context.Name || !HasOrdinaryClosedTryTarget(finish)
                || ReadKeyedPairArithmetic(size, count) is not { } increment)
            {
                return null;
            }

            bool pair = list.Tail is null && MatchesVariables(list.Items, first, second);
            if (!pair && !(list.Tail is Expr.Variable suffix && suffix.Name == second.Name && MatchesVariables(list.Items, first)))
            {
                return null;
            }

            return () =>
            {
                EmitBranchCall(convert, owner.lastEmittedLine);
                owner.EmitTuplePart(0, 0, 1);
                EmitSeededIncrement(
                    increment,
                    2,
                    XRegisterTag,
                    1,
                    1,
                    minimum
                );
                EmitOwnedRecordHeap(pair ? 4 : 2, 2);
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitTuplePart(0, 2, 0);
                if (pair)
                {
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        0
                    );
                }

                EmitFormatCons(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(finish, 1, owner.lastEmittedLine);
            };
        }

        private bool HasIncomingCons(FunctionDefinition function, int column) =>
            HasOnlyLocalCalls(function, function.Arity, (caller, site) => IsProvenConsUse(caller, site, column));

        private static bool IsProvenConsUse(FunctionDefinition caller, Expr.Call site, int column) =>
                site.Arguments[column] is Expr.List { Items.Count: > 0 } or Expr.Literal { Value: Cons }
                || site.Arguments[column] is Expr.Variable variable && caller.Clauses.Any(row =>
                    HasUnshadowedInvocation(row, site) && row.Patterns.OfType<AliasPattern>().Any(alias =>
                        TryReadPatternAlias(alias, out var name, out var shape) && name.Name == variable.Name
                        && shape is Erlang.Pattern.List { Items.Count: > 0 }));

        private bool TryEmitSelectedCountedTriple(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 4
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable option,
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable names, Erlang.Pattern.Variable tag],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable selected, Value: Expr.Call
                                {
                                    Arguments: [Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable rest },
                                Expr.Variable lookup, var initial]
                                } collect
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable count, Value: Expr.Case
                                {
                                    Value: Expr.Variable source, Clauses: [
                                    {
                                        Guard: null, Patterns: [var nil], Body: Expr.Binary
                                        {
                                            Left: Expr.Call measure,
                                            Operator: ErlangOperators.Plus or ErlangOperators.Minus, Right: Expr.Literal adjustment
                                        } add
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable skipped, Erlang.Pattern.Variable max] }],
                                        Body: Expr.Variable fromPair
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }]
                                }
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable sequence, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable length, Expr.Variable positions, var offset]
                                } assemble
                            },
                        var producer, var consumer]
                        }
                    }]
                || !DistinctBindings(
                    option,
                    head,
                    tail,
                    names,
                    tag,
                    selected,
                    count,
                    sequence
                )
                || !IndependentVariables(
                    [skipped, max],
                    option,
                    head,
                    tail,
                    names,
                    tag,
                    selected
                )
                || !DistinctBindings(
                    other,
                    option,
                    head,
                    tail,
                    names,
                    tag,
                    selected
                ) || IsWildcard(max)
                || source.Name != option.Name || first.Name != head.Name || rest.Name != tail.Name || lookup.Name != names.Name
                || fromPair.Name != max.Name || other.Name != same.Name || !IsEmptyListPattern(nil)
                || length.Name != count.Name || positions.Name != selected.Name || !MatchesVariables(measure.Arguments, selected)
                || !TryFoldSourceConstant(initial, out var seed) || !TryFoldSourceConstant(offset, out var start)
                || !BindActionCall(ref collect) || !BindActionCall(ref measure) || !BindActionCall(ref assemble)
                || ReadCountedTripleTail(
                    producer,
                    consumer,
                    sequence,
                    tag,
                    option,
                    head,
                    tail,
                    names,
                    selected,
                    count
                ) is not { } finish
                || !HasIncomingCons(function, 1))
            {
                return false;
            }

            int list = Label();
            int fallback = Label();
            int join = Label();
            EmitFrameAllocation(4, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(seed, 2);
            var at = EmitBranchCall(collect, location);
            SaveOutgoingX(0, 0);
            owner.Op(IsTuple, LabelTag, list);
            owner.Operand(YRegisterTag, 2);
            owner.Op(TestArity, LabelTag, fallback);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(
                2,
                1,
                0,
                YRegisterTag
            );
            JumpTo(join);
            Mark(list);
            owner.EmitNilTest(YRegisterTag, 2, fallback);
            EmitFrameInitialization(2, 3);
            at = EmitBranchCall(measure, at);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(adjustment.Value);
            owner.Operand(XRegisterTag, 0);
            JumpTo(join);
            Mark(fallback);
            ReloadOutgoingY(2, 0);
            Mark(join);
            owner.EmitConstant(start, 2);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(assemble, owner.lastEmittedLine);
            finish();

            return true;
        }
    }
}
