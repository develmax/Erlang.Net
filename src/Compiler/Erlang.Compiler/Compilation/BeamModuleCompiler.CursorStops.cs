using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // At a cursor split the tail, original cons and accumulator have
        // independent live ranges. Only a call which needs one of them
        // afterwards pays for the corresponding save.
        private bool TryEmitCursorStops(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 4
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable initial],
                    Body: Expr.Tuple { Items: [Expr.Call finish, var defaultValue] }
                }
                || !IsEmptyListPattern(empty) || IsWildcard(initial) || !MatchesVariables(finish.Arguments, initial)
                || !BindColumnCall(ref finish) || !TryFoldSourceConstant(defaultValue, out var value)
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable current],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable next, Expr.List
                        { Items: [Expr.Variable element], Tail: Expr.Variable previous }]
                    } recur
                }
                || !DistinctBindings(head, tail, current) || !HasOrdinaryClosedTryTarget(recur)
                || head.Name != element.Name || tail.Name != next.Name || current.Name != previous.Name)
            {
                return false;
            }

            var stops = new SortedDictionary<System.Numerics.BigInteger, Action>();
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable acc],
                        Body: Expr.Tuple { Items: [var left, var right] }
                    })
                {
                    return false;
                }

                if (pattern is AliasPattern
                    {
                        Left: Erlang.Pattern.Variable whole, Right: Erlang.Pattern.List
                        { Items: [Erlang.Pattern.Literal { Value: Integer delimiter }], Tail: Erlang.Pattern.Variable ignored }
                    }
                    && IsWildcard(ignored) && DistinctBindings(whole, acc)
                    && left is Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Call transform,
                        Right: Expr.Variable original
                    } append && original.Name == whole.Name
                    && MatchesVariables(transform.Arguments, acc) && BindColumnCall(ref transform)
                    && TryFoldSourceConstant(right, out var fallback))
                {
                    if (!stops.TryAdd(
                        delimiter.Value,
                        () =>
                    {
                        EmitFrameAllocation(2, 1);
                        SaveOutgoingX(0, 0);
                        owner.MoveToX0(XRegisterTag, 1);
                        var at = EmitBranchCall(transform, location);
                        ReloadOutgoingY(0, 1);
                        EmitRangeTrim(1, 0);
                        EmitBranchCall(FoldAppendCall(append), at);
                        ReturnWithConstant(fallback);
                    }
                    ))
                    {
                        return false;
                    }
                }
                else if (ReadRetainedPrefix(pattern) is { Prefix: [Integer key], Tail: var rest }
                    && DistinctBindings(rest, acc) && left is Expr.Variable first && first.Name == rest.Name
                    && right is Expr.Call { Arguments: [Expr.Call prepare, ..] } consume
                    && MatchesVariables(prepare.Arguments, acc) && BindColumnCall(ref prepare)
                    && BindColumnCall(ref consume) && ReadSplitConstants(consume, out var constants))
                {
                    if (!stops.TryAdd(
                        key.Value,
                        () =>
                    {
                        EmitFrameAllocation(4, 1);
                        SaveOutgoingX(3, 0);
                        owner.MoveToX0(XRegisterTag, 1);
                        var at = EmitBranchCall(prepare, location);
                        owner.EmitIndependentCallMoves(constants);
                        EmitBranchCall(consume, at);
                        EmitOwnedRecordHeap(3, 1);
                        owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
                        owner.EmitFrameReturn(1);
                    }
                    ))
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            var blocks = stops.Reverse().Select(stop => (stop.Key, Emit: stop.Value, Entry: Label())).ToArray();
            int keep = Label();
            int end = Label();
            EmitProjectList(
                0,
                2,
                3,
                end
            );
            EmitLiteralBranches(2, keep, blocks.Select(row => ((Term)new Integer(row.Key), row.Entry)).ToArray());
            foreach (var block in blocks)
            {
                Mark(block.Entry);
                block.Emit();
            }

            Mark(keep);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitPreparedTail(recur, location);

            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(finish, location);
            ReturnWithConstant(value);

            return true;

            void ReturnWithConstant(Term result)
            {
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(result);
                owner.EmitFrameReturn(0);
            }
        }
    }
}
