using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedListFilter(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count is not (4 or 5)
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable result],
                    Body: Expr.Tuple { Items: [Expr.Literal done, Expr.Variable value] }
                }
                || !IsEmptyListPattern(nil) || IsWildcard(result) || result.Name != value.Name
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [var item], Tail: { } tail }, var unused], Body: Expr.Literal rejected
                }
                || !IndependentVariables([item, tail, unused])
                || function.Clauses[^3] is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer skip }], Tail: Erlang.Pattern.Variable rest },
                    Erlang.Pattern.Variable saved], Body: Expr.Call bypass
                }
                || !DistinctBindings(rest, saved) || !MatchesVariables(bypass.Arguments, rest, saved)
                || !TryResolveOrdinaryCallTarget(bypass, out var fallback))
            {
                return false;
            }

            var bounds = new List<(long Lower, long Upper)>();
            var keys = new List<Integer>();
            Expr.Call? accept = null;
            foreach (var row in function.Clauses.SkipLast(3))
            {
                if (row is not
                    {
                        Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable next },
                        Erlang.Pattern.Variable acc], Guard: { } guard,
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable continueWith,
                            Expr.List { Items: [Expr.Variable copy], Tail: Expr.Variable prior }]
                        } target
                    }
                    || !DistinctBindings(head, next, acc) || head.Name != copy.Name || acc.Name != prior.Name || next.Name != continueWith.Name
                    || target.DynamicRemote || target.Module is not null || target.Function != function.Name
                    || !HasOrdinaryClosedTryTarget(target))
                {
                    return false;
                }

                accept ??= target;
                if (function.Clauses.Count == 4 && guard is Expr.GuardAlternatives alternatives)
                {
                    foreach (var alternative in alternatives.Items)
                    {
                        if (alternative is not Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable input,
                                Right: Expr.Literal { Value: Integer key }
                            } || input.Name != head.Name || key.Equals(skip) || keys.Contains(key))
                        {
                            return false;
                        }

                        keys.Add(key);
                    }
                }
                else if (PredicateConjuncts(guard).ToArray() is [var low, var high]
                    && ReadInclusiveListIntegerBound(low, head.Name, true) is long lower
                    && ReadInclusiveListIntegerBound(high, head.Name, false) is long upper && lower < upper)
                {
                    bounds.Add((lower, upper));
                }
                else
                {
                    return false;
                }
            }

            if (keys.Count < 2 && (bounds.Count != 2 || bounds[0].Upper >= bounds[1].Lower || skip.Value >= bounds[0].Lower))
            {
                return false;
            }

            int keep = Label();
            int advance = Label();
            int reject = Label();
            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            if (keys.Count > 0)
            {
                owner.EmitMembershipSelect(2, reject, keys.Append(skip).OrderBy(k => k.Value)
                    .Select(k => ((Term)k, k.Equals(skip) ? advance : keep)));
            }
            else
            {
                owner.Op(IsGreaterOrEqual, LabelTag, advance);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(Term.I(bounds[0].Lower));
                owner.Op(IsLess, LabelTag, keep);
                owner.LiteralOperand(Term.I(bounds[0].Upper));
                owner.EmitTypedRegister(2, AnyTypeBits, lower: bounds[0].Lower);
                owner.Op(IsGreaterOrEqual, LabelTag, advance);
                owner.EmitTypedRegister(2, AnyTypeBits, lower: bounds[0].Upper);
                owner.LiteralOperand(Term.I(bounds[1].Lower));
                owner.Op(IsGreaterOrEqual, LabelTag, reject);
                owner.LiteralOperand(Term.I(bounds[1].Upper));
                owner.EmitTypedRegister(2, AnyTypeBits, lower: bounds[1].Lower);
            }

            Mark(keep);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            EmitPreparedTail(accept!, location);
            Mark(advance);
            if (bounds.Count > 0)
            {
                owner.Op(ExactEqualTest, LabelTag, reject);
                owner.EmitTypedRegister(2, NumberTypeBits, upper: bounds[1].Lower);
                owner.LiteralOperand(skip);
            }
            EmitPreparedTail(bypass with { Module = fallback }, location);
            Mark(reject);
            owner.EmitLiteralReturn(rejected.Value);
            Mark(finish);
            if (!owner.HasProperListEntryFact((function.Name, function.Arity), 0)
                && !HasProperListEntry(function, 0, followForwarding: true))
            {
                owner.EmitNilTest(XRegisterTag, 0, failure);
            }

            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(done.Value);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
