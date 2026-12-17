using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record AccumulatorAlternative(
            Expr.Call Call,
            Expr.Call? Reverse,
            Term? State,
            Term? Value
        );

        private bool TryEmitClassifiedAccumulators(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable state, Erlang.Pattern.Variable groups, Erlang.Pattern.Variable part
                    ], Guard: null, Body: Expr.Case { Value: Expr.Variable tested, Clauses: [.., var last] } choice
                },
                {
                    Patterns: [var nil, Erlang.Pattern.Variable final, Erlang.Pattern.Variable previous, Erlang.Pattern.Variable current],
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable all,
                            Value: Expr.List { Items: [Expr.Call finish], Tail: Expr.Variable suffix }
                        }, var product
                    ]
                    }
                }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(
                    head,
                    rest,
                    state,
                    groups,
                    part
                ) || tested.Name != head.Name
                || !DistinctBindings(
                    final,
                    previous,
                    current,
                    all
                ) || previous.Name != suffix.Name
                || !IsListReverse(finish) || !MatchesVariables(finish.Arguments, current)
                || (product is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : product)
                    is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable mode, Expr.Call combine] }
                || mode.Name != final.Name || !IsListReverse(combine) || !MatchesVariables(combine.Arguments, all)
                || choice.Clauses.Count < 3 || last is not
                {
                    Guard: null, Patterns: [var otherwise], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable next, Expr.Variable same, Expr.Variable earlier,
                        Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable retained }
                    ]
                    } add
                }
                || !IsWildcard(otherwise) || !Self(add) || next.Name != rest.Name || same.Name != state.Name
                || earlier.Name != groups.Name || item.Name != head.Name || retained.Name != part.Name)
            {
                return false;
            }

            var actions = new SortedDictionary<long, AccumulatorAlternative>();
            foreach (var clause in choice.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer literal }],
                        Body: Expr.Call { Arguments: [Expr.Variable cursor, var flag, var stack, var acc] } step
                    } || cursor.Name != rest.Name || !Self(step) || TermOrderLowerBound(literal) is not long key
                    || actions.ContainsKey(key))
                {
                    return false;
                }

                if (flag is Expr.Variable passthrough && passthrough.Name == state.Name && IsNilExpression(acc)
                    && stack is Expr.List { Items: [Expr.Call reverse], Tail: Expr.Variable tail }
                    && tail.Name == groups.Name && IsListReverse(reverse) && MatchesVariables(reverse.Arguments, part))
                {
                    actions.Add(key, new AccumulatorAlternative(
                        step,
                        reverse,
                        null,
                        null
                    ));
                }
                else if (TryFoldSourceConstant(flag, out var updated) && stack is Expr.Variable old && old.Name == groups.Name
                    && acc is Expr.List { Items: [var replacement], Tail: Expr.Variable saved }
                    && saved.Name == part.Name && TryFoldSourceConstant(replacement, out var constant))
                {
                    actions.Add(key, new AccumulatorAlternative(
                        step,
                        null,
                        updated,
                        constant
                    ));
                }
                else
                {
                    return false;
                }
            }

            var blocks = actions.Reverse().Select(row => (row.Key, row.Value, Entry: Label())).ToArray();
            int append = Label();
            int end = Label();
            EmitProjectList(
                0,
                4,
                0,
                end
            );
            EmitLiteralBranches(4, append, blocks.Select(row => ((Term)Term.I(row.Key), row.Entry)).ToArray());
            foreach (var (_, action, entry) in blocks)
            {
                Mark(entry);
                if (action.Reverse is { } reverse)
                {
                    EmitFrameAllocation(4, 3);
                    SaveOutgoingX(0, 0);
                    SaveOutgoingX(2, 1);
                    SaveOutgoingX(1, 2);
                    owner.MoveToX0(XRegisterTag, 3);
                    EmitBranchCall(reverse, location);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        1,
                        2
                    );
                    ReloadOutgoingY(2, 1);
                    owner.EmitConstant(Nil.Value, 3);
                    ReloadOutgoingY(0, 0);
                    EmitProtectedProjectionTail(action.Call, 3, location);
                }
                else
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 4);
                    EmitBranchCons(() => owner.LiteralOperand(action.Value!), 3, 3);
                    owner.EmitConstant(action.State!, 1);
                    EmitPreparedTail(action.Call, location);
                }
            }

            Mark(append);
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitFormatCons(
                XRegisterTag,
                4,
                XRegisterTag,
                3,
                3
            );
            EmitPreparedTail(add, location);
            Mark(end);
            EmitProjectionTest(IsNil, 0, failure);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(finish, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                0,
                0
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(combine, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;

            bool Self(Expr.Call call) =>
                call.Function == function.Name && call.Arguments.Count == 4 && HasOrdinaryClosedTryTarget(call);
        }
    }
}
