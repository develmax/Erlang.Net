using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A failed lower comparison bounds the next numeric alternative.
        // On success of the first lower comparison non-numbers still remain
        // possible until the upper comparison succeeds.
        private sealed record OrderedScan(Expr.Call Next, List<(long Low, long High)> Ranges, List<Integer> Singles);

        private OrderedScan? ReadOrderedScan(IEnumerable<Clause> rows)
        {
            var ranges = new List<(long Low, long High)>();
            var singles = new List<Integer>();
            Expr.Call? next = null;
            foreach (var row in rows)
            {
                if (row is not
                    {
                        Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable acc], Guard: Expr.GuardAlternatives { Items: var alternatives },
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable suffix, Expr.List
                            { Items: [Expr.Variable item], Tail: Expr.Variable rest }]
                        } call
                    }
                    || !DistinctBindings(head, tail, acc) || head.Name != item.Name
                    || suffix.Name != tail.Name || rest.Name != acc.Name
                    || !HasOrdinaryClosedTryTarget(call) || next != null && next.Function != call.Function)
                {
                    return null;
                }

                next ??= call;
                foreach (var alternative in alternatives)
                {
                    if (alternative is Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual,
                            Left: Expr.Variable name, Right: Expr.Literal { Value: Integer key }
                        } && name.Name == head.Name)
                    {
                        singles.Add(key);
                        continue;
                    }

                    if (singles.Count != 0 || !ReadDescendingInterval(alternative, head.Name, ranges))
                    {
                        return null;
                    }
                }
            }

            return next == null || ranges.Count < 2 ? null : new OrderedScan(next, ranges, singles);
        }

        private static bool ReadDescendingInterval(Expr alternative, string input, List<(long Low, long High)> ranges)
        {
            if (ReadConjuncts(alternative) is not [var start, var end]
                || ReadInclusiveListIntegerBound(start, input, true) is not long low
                || ReadInclusiveListIntegerBound(end, input, false) is not long high
                || low < BeamBinaryExtractRangeLimits.MinimumEncodedInteger
                || high > BeamBinaryExtractRangeLimits.MaximumEncodedInteger || low >= high
                || ranges.Count != 0 && ranges[^1].Low <= high)
            {
                return false;
            }

            ranges.Add((low, high));

            return true;
        }

        private void EmitOrderedScan(OrderedScan plan, int register, int fail)
        {
            int other = plan.Singles.Count > 0 ? Label() : fail;
            int hit = Label();
            long? previous = null;
            for (int i = 0; i < plan.Ranges.Count; i++)
            {
                var (low, high) = plan.Ranges[i];
                bool last = i + 1 == plan.Ranges.Count;
                int next = last ? other : Label();
                owner.Op(IsGreaterOrEqual, LabelTag, next);
                if (previous.HasValue)
                {
                    owner.EmitTypedRegister(register, NumberTypeBits, upper: previous);
                }
                else
                {
                    owner.Operand(XRegisterTag, register);
                }

                owner.LiteralOperand(Term.I(low));
                bool invert = last && plan.Singles.Count > 0;
                owner.Op(invert ? IsLess : IsGreaterOrEqual, LabelTag, invert ? hit : other);
                owner.LiteralOperand(Term.I(high));
                owner.EmitTypedRegister(
                    register,
                    previous.HasValue ? NumberTypeBits : AnyTypeBits,
                    low,
                    previous
                );
                if (!last)
                {
                    JumpTo(hit);
                    Mark(next);
                }

                previous = low;
            }

            if (plan.Singles.Count > 0)
            {
                Mark(other);
                for (int i = 0; i < plan.Singles.Count; i++)
                {
                    bool last = i + 1 == plan.Singles.Count;
                    owner.Op(last ? NumericEqualTest : NumericNotEqualTest, LabelTag, last ? fail : hit);
                    owner.Operand(XRegisterTag, register);
                    owner.LiteralOperand(plan.Singles[i]);
                }
            }

            Mark(hit);
        }

        private bool TryEmitOrderedListEntry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count is not (2 or 3)
                || function.Clauses[^1] is not { Guard: null } fallback || !HasUnconditionalParameters(fallback)
                || !TryFoldSourceConstant(fallback.Body, out var result)
                || ReadOrderedScan([function.Clauses[0]]) is not { } plan)
            {
                return false;
            }

            bool empty = HasOnlyLocalCalls(function, 2, (_, call) => IsNilExpression(call.Arguments[1]));
            Action<int>? finish = null;
            if (function.Clauses.Count == 3)
            {
                if (empty || function.Clauses[1] is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Literal marker],
                            Tail: Erlang.Pattern.Variable tail
                        }, Erlang.Pattern.Variable acc],
                        Body: Expr.Tuple { Items: [Expr.Call { Arguments: [Expr.Call reverse] } convert, Expr.Variable data] }
                    }
                    || !DistinctBindings(tail, acc) || data.Name != tail.Name
                    || !MatchesVariables(reverse.Arguments, acc) || !BindColumnCall(ref reverse) || !BindColumnCall(ref convert))
                {
                    return false;
                }

                finish = reject =>
                {
                    EmitExactInput(2, marker.Value, reject);
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(0, 0);
                    owner.MoveToX0(XRegisterTag, 1);
                    var at = EmitBranchCall(reverse, location);
                    EmitBranchCall(convert, at);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                };
            }

            int failed = Label();
            int miss = finish == null ? failed : Label();
            int head = empty ? 1 : 2;
            owner.EmitNonemptyList(0, failed);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, head);
            owner.Operand(XRegisterTag, 0);
            EmitOrderedScan(plan, head, miss);
            EmitOwnedRecordHeap(ConsHeapWords, head + 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, head), empty ? null : 1, 1);
            EmitPreparedTail(plan.Next, location);
            if (finish != null)
            {
                Mark(miss);
                finish(failed);
            }

            Mark(failed);
            owner.EmitLiteralReturn(result);

            return true;
        }
    }
}
