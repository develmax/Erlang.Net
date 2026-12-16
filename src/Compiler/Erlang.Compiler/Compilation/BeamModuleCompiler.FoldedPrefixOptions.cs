using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FoldedPrefixOption(Integer[] Key, Action Emit);

        private bool TryEmitFoldedPrefixOptions(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [var discarded], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable context, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Call more
                }]
                || !DistinctBindings(
                    tail,
                    context,
                    a,
                    b
                ) || !IndependentVariables(
                    [discarded],
                    tail,
                    context,
                    a,
                    b
                )
                || !MatchesVariables(
                    more.Arguments,
                    tail,
                    context,
                    a,
                    b
                ) || !TryResolveOrdinaryCallTarget(more, out _))
                return false;

            int skip = 0;
            var options = new List<FoldedPrefixOption>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [var first, ..], Tail: Erlang.Pattern.Variable rest } list,
                        Erlang.Pattern.Variable state, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                    }
                    || !DistinctBindings(
                        rest,
                        state,
                        left,
                        right
                    ) || ReadClosedListPattern(first) is not Cons word)
                    return false;

                var key = new List<Integer>();
                Term cursor = word;
                while (cursor is Cons { Head: Integer letter } item && letter.Value >= int.MinValue && letter.Value <= int.MaxValue)
                {
                    key.Add(letter);
                    cursor = item.Tail;
                }

                // A terminal that is itself a prefix requires a distinct nil arm.
                if (cursor is not Nil || key.Count >= CoreAliasDepthLimit || options.Any(option =>
                    option.Key.Zip(key).All(pair => pair.First.Value == pair.Second.Value)))
                    return false;

                Action? action = list.Items.Count switch
                {
                    1 => ReadPairedPrefixEnd(
                        clause.Body,
                        rest,
                        state,
                        left,
                        right
                    ),
                    2 when list.Items[1] is Erlang.Pattern.Variable value && DistinctBindings(
                        rest,
                        state,
                        left,
                        right,
                        value
                    ) =>
                        ReadPrefixPush(
                            clause.Body,
                            rest,
                            state,
                            left,
                            right,
                            value
                        ),
                    _ => null
                };

                if (action is null)
                    return false;

                options.Add(new(key.ToArray(), action));
            }

            skip = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            EmitLevel(options.ToArray(), 0);
            Mark(skip);
            EmitPreparedTail(more, location);

            return true;

            Action? ReadPrefixPush(
                Expr body,
                Erlang.Pattern.Variable rest,
                Erlang.Pattern.Variable state,
                Erlang.Pattern.Variable left,
                Erlang.Pattern.Variable right,
                Erlang.Pattern.Variable value
            )
            {
                if (body is not Expr.Call { Arguments: [Expr.Variable stream, Expr.Variable retained, var lhs, var rhs] } next
                    || !TryResolveOrdinaryCallTarget(next, out _) || stream.Name != rest.Name || retained.Name != state.Name)
                    return null;

                int destination;
                if (Pushes(lhs, left) && rhs is Expr.Variable keepRight && keepRight.Name == right.Name)
                    destination = 2;
                else if (Pushes(rhs, right) && lhs is Expr.Variable keepLeft && keepLeft.Name == left.Name)
                    destination = 3;
                else
                    return null;

                return () =>
                {
                    owner.EmitNonemptyList(0, skip);
                    EmitOwnedRecordHeap(ConsHeapWords, 4);
                    owner.EmitListParts(
                        0,
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        0
                    );
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 4), destination, destination);
                    EmitPreparedTail(next, location);
                };

                bool Pushes(Expr branch, Erlang.Pattern.Variable prior) =>
                    branch is Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable previous }
                        && item.Name == value.Name && previous.Name == prior.Name;
            }

            void EmitLevel(FoldedPrefixOption[] rows, int index)
            {
                if (rows.Length == 1)
                {
                    var leaf = rows[0];
                    if (leaf.Key.Length == index)
                    {
                        EmitProjectionTest(IsNil, 4, skip);
                    }
                    else
                    {
                        owner.Op(ExactEqualTest, LabelTag, skip);
                        owner.Operand(XRegisterTag, 4);
                        owner.LiteralOperand(Term.List(leaf.Key.Skip(index).Cast<Term>().ToArray()));
                    }

                    leaf.Emit();

                    return;
                }

                owner.EmitNonemptyList(4, skip);
                owner.EmitListParts(
                    4,
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    4
                );
                var groups = rows.GroupBy(row => row.Key[index]).OrderByDescending(group => group.Key.Value).ToArray();
                if (groups.Length == 1)
                {
                    owner.Op(ExactEqualTest, LabelTag, skip);
                    owner.Operand(XRegisterTag, 5);
                    owner.LiteralOperand(groups[0].Key);
                    EmitLevel(rows, index + 1);

                    return;
                }

                var arms = groups.Select(group => (Group: group, Target: Label())).ToArray();
                EmitLiteralBranches(5, skip, arms.Select(arm => ((Term)arm.Group.Key, arm.Target)).ToArray());
                foreach (var arm in arms)
                {
                    Mark(arm.Target);
                    EmitLevel(arm.Group.ToArray(), index + 1);
                }
            }
        }

        private Action? ReadPairedPrefixEnd(
            Expr body,
            Erlang.Pattern.Variable rest,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: Expr.Call { Arguments: [Expr.Call first, Expr.Variable x] } makeLeft },
                    Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: Expr.Call { Arguments: [Expr.Call second, Expr.Variable y] } makeRight },
                    Expr.Tuple
                    {
                        Items: [Expr.Variable remaining, Expr.List
                        {
                            Tail: null, Items: [
                        Expr.Tuple { Items: [Expr.Literal keyA, Expr.Variable l] }, Expr.Tuple { Items: [Expr.Literal keyB, Expr.Variable r] }]
                        }]
                    }]
                }
                || !DistinctBindings(
                    rest,
                    context,
                    left,
                    right,
                    a,
                    b
                ) || !MatchesVariables(first.Arguments, left)
                || !MatchesVariables(second.Arguments, right) || context.Name != x.Name || context.Name != y.Name
                || rest.Name != remaining.Name || a.Name != l.Name || b.Name != r.Name
                || !new[] { first, second, makeLeft, makeRight }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return null;

            return () =>
            {
                EmitFrameAllocation(4, 3);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(3, 1);
                SaveOutgoingX(1, 2);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(first, location);
                ReloadOutgoingY(2, 1);
                at = EmitBranchCall(makeLeft, at);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(second, at);
                ReloadOutgoingY(2, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, 2);
                EmitBranchCall(makeRight, at);
                EmitOwnedRecordHeap(3 * 3 + 2 * ConsHeapWords, 1);
                EmitMatchPair(keyB.Value);
                EmitWindowSingleton(XRegisterTag, 0, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(keyA.Value);
                owner.Operand(YRegisterTag, 0);
                EmitDigitCons(XRegisterTag, 1);
                owner.EmitTagMatchTuple(0, (YRegisterTag, 1), (XRegisterTag, 0));
                owner.EmitFrameReturn(2);
            };
        }
    }
}
