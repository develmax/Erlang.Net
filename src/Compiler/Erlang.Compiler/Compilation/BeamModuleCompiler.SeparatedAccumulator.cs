using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SeparatedAccumulator(
            Expr.Call Empty,
            Term Separator,
            Expr.Call Finish,
            Expr.Call Split,
            Expr.Call Advance
        );

        private SeparatedAccumulator? ReadSeparatedAccumulator(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [var nil, Erlang.Pattern.Variable last], Guard: null,
                    Body: Expr.List { Items: [Expr.Call empty], Tail: null }
                },
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal separator], Tail: Erlang.Pattern.Variable suffix }, Erlang.Pattern.Variable saved
                    ], Guard: null, Body: Expr.List
                    {
                        Items: [Expr.Call finish], Tail: Expr.Call { Arguments: [Expr.Variable next, var initial] } split
                    }
                },
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable acc
                    ], Guard: null, Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable more, Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable previous }
                    ]
                    } advance
                }]
                || !IsEmptyListPattern(nil) || !IsNilExpression(initial) || IsWildcard(last)
                || !DistinctBindings(suffix, saved) || !DistinctBindings(item, rest, acc)
                || !IsListReverse(empty) || !MatchesVariables(empty.Arguments, last)
                || !IsListReverse(finish) || !MatchesVariables(finish.Arguments, saved)
                || suffix.Name != next.Name || rest.Name != more.Name || item.Name != value.Name || previous.Name != acc.Name
                || !HasOrdinaryClosedTryTarget(split) || !HasOrdinaryClosedTryTarget(advance)
                || split.Function != function.Name || advance.Function != function.Name)
            {
                return null;
            }

            return new SeparatedAccumulator(
                empty,
                separator.Value,
                finish,
                split,
                advance
            );
        }

        private bool TryEmitSeparatedAccumulator(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || ReadSeparatedAccumulator(function) is not { } plan)
            {
                return false;
            }

            int advance = Label();
            int end = Label();
            EmitProjectList(
                0,
                2,
                0,
                end
            );
            EmitProjectionTest(ExactEqualTest, 2, advance);
            owner.LiteralOperand(plan.Separator);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(plan.Finish, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(Nil.Value, 1);
            EmitBranchCall(plan.Split, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            Mark(advance);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitFormatCons(
                XRegisterTag,
                2,
                XRegisterTag,
                1,
                1
            );
            EmitPreparedTail(plan.Advance, location);
            Mark(end);
            EmitProjectionTest(IsNil, 0, failure);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(plan.Empty, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
