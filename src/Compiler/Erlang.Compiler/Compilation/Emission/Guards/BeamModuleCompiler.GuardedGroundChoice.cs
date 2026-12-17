using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedGroundChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable original, Erlang.Pattern.Variable selector,
                        Erlang.Pattern.Variable input, Erlang.Pattern.Variable last
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                            Value: Expr.Call prepare
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable test, Clauses: [_, _, .., { Guard: null, Patterns: [var any], Body: var reject }]
                            } choice
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable final, Value: Expr.Call finish },
                        Expr.Tuple output
                    ]
                    }
                }
            ]
                || !DistinctBindings(
                    first,
                    original,
                    selector,
                    input,
                    last,
                    left,
                    right,
                    selected,
                    final
                )
                || !MatchesVariables(prepare.Arguments, last, original) || !HasOrdinaryClosedTryTarget(prepare)
                || !HasFixedTupleCallResult(prepare, 2) || !IsEffectWildcard(any) || test.Name != selector.Name
                || ReadAppendedFailure(reject) is not { Append.Right: Expr.Variable suffix } failure || suffix.Name != selector.Name
                || !MatchesVariables(
                    finish.Arguments,
                    first,
                    left,
                    input
                ) || !TryResolveOrdinaryCallTarget(finish, out var target)
                || !MatchesVariables(
                    output.Items,
                    left,
                    right,
                    selected,
                    final
                ))
            {
                return false;
            }

            int invalid = 0;
            int join = 0;
            int remaining = choice.Clauses.Count - 1;
            var arms = new List<GroundBranch>();
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not { Patterns: [var key], Body: Expr.Literal result }
                    || ReadGroundIntegerList(key) is not { } text || !CanSplitPrefix(arms, text))
                {
                    return false;
                }

                Term? compare = null;
                if (row.Guard is not null)
                {
                    if (row.Guard is not Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable value, Right: Expr.Literal expected
                        }
                        || value.Name != right.Name)
                    {
                        return false;
                    }
                    compare = expected.Value;
                }

                arms.Add(new(
                    text,
                    _ => () =>
                {
                    if (compare is not null)
                    {
                        owner.Op(ExactEqualTest, LabelTag, invalid);
                        owner.Operand(YRegisterTag, 1);
                        owner.LiteralOperand(compare);
                    }
                    owner.EmitConstant(result.Value, 3, YRegisterTag);
                    if (--remaining > 0)
                    {
                        JumpTo(join);
                    }
                }
                ));
            }

            var dispatch = PlanGroundChoice(
                arms,
                3,
                1,
                () => invalid,
                () => EmitRangeProjection(0, 1, 1),
                inputTag: YRegisterTag
            );
            invalid = Label();
            join = Label();
            EmitFrameAllocation(5, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(0, 4);
            owner.MoveToX0(XRegisterTag, 4);
            var at = EmitBranchCall(prepare, location);
            dispatch();

            Mark(join);
            EmitRangeProjection(0, 0, 0);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(4, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 3);
            EmitBranchCall(finish with { Module = target }, at);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);

            Mark(invalid);
            ReloadOutgoingY(3, 1);
            EmitRangeTrim(5, 0);
            EmitAppendedFailure(failure, at);

            return true;
        }
    }
}
