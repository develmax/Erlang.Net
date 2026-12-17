using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SplitAccumulatorResult(
            Expr.Call Finish,
            Expr.Call First,
            Expr.Call? Second,
            Term Tag,
            Term? Default
        );

        private SplitAccumulatorResult? ReadSplitAccumulatorResult(
            Expr body,
            Erlang.Pattern.Variable accumulator,
            Erlang.Pattern.Variable? other
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable reversed, Value: Expr.Call finish }, var constructed
                ]
                }
                || !IsListReverse(finish) || !MatchesVariables(finish.Arguments, accumulator)
                || !DistinctBindings(accumulator, reversed) || other is not null && !DistinctBindings(accumulator, reversed, other)
                || (constructed is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : constructed)
                    is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Call first, var tail] }
                || !HasOrdinaryClosedTryTarget(first) || !MatchesVariables(first.Arguments, reversed))
            {
                return null;
            }

            if (other is null)
            {
                return TryFoldSourceConstant(tail, out var literal)
                    ? new SplitAccumulatorResult(
                        finish,
                        first,
                        null,
                        tag.Value,
                        literal
                    )
                    : null;
            }

            if (constructed is Expr.RecordConstruction source
                && (source.Fields is not [var left, var right]
                    || !ReferenceEquals(left.Value, first) || !ReferenceEquals(right.Value, tail)))
            {
                return null;
            }

            return tail is Expr.Call second && HasOrdinaryClosedTryTarget(second) && MatchesVariables(second.Arguments, other)
                ? new SplitAccumulatorResult(
                    finish,
                    first,
                    second,
                    tag.Value,
                    null
                )
                : null;
        }

        private bool TryEmitSplitAccumulatorResults(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [var nil, Erlang.Pattern.Variable last], Guard: null, Body: var single },
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal separator], Tail: Erlang.Pattern.Variable suffix }, Erlang.Pattern.Variable saved
                    ], Guard: null, Body: var pair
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
                || !IsEmptyListPattern(nil) || !DistinctBindings(item, rest, acc)
                || rest.Name != more.Name || item.Name != value.Name || previous.Name != acc.Name
                || !HasOrdinaryClosedTryTarget(advance) || advance.Function != function.Name
                || ReadSplitAccumulatorResult(single, last, null) is not { } empty
                || ReadSplitAccumulatorResult(pair, saved, suffix) is not { } split)
            {
                return false;
            }

            int next = Label();
            int end = Label();
            EmitProjectList(
                0,
                2,
                0,
                end
            );
            EmitProjectionTest(ExactEqualTest, 2, next);
            owner.LiteralOperand(separator.Value);
            Finish(split, 1);
            Mark(next);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitFormatCons(
                XRegisterTag,
                2,
                XRegisterTag,
                1,
                1
            );
            EmitPreparedTail(advance, location);
            Mark(end);
            EmitProjectionTest(IsNil, 0, failure);
            Finish(empty, 0);

            return true;

            void Finish(SplitAccumulatorResult result, int frame)
            {
                EmitFrameAllocation(2, frame);
                if (frame != 0)
                {
                    SaveOutgoingX(0, 0);
                }

                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(result.Finish, location);
                at = EmitBranchCall(result.First, at);
                if (result.Second is { } second)
                {
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    EmitBranchCall(second, at);
                }

                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(result.Tag);
                if (frame != 0)
                {
                    owner.Operand(YRegisterTag, 0);
                }

                owner.Operand(XRegisterTag, 0);
                if (result.Default is { } fallback)
                {
                    owner.LiteralOperand(fallback);
                }

                owner.EmitFrameReturn(frame);
            }
        }
    }
}
