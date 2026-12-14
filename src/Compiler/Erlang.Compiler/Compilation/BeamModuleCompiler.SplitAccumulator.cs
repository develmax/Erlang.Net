using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SplitAccumulator(
            HeadSplitFrame Frame,
            Expr.Call Change,
            Expr.Call Advance,
            Expr.Call Skip
        );

        // Both recursive edges preserve the second input. A success consumes
        // one element, prepends it to the third input and replaces the fourth.
        private SplitAccumulator? ReadSplitAccumulator(FunctionDefinition function)
        {
            if (function.Arity != 4 || function.Clauses is not
                [
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable keys, Erlang.Pattern.Variable kept, Erlang.Pattern.Variable rest]
                },
                {
                    Guard: null,
                    Patterns: [var empty, var unused, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Tuple { Items: var outputs }
                }
                ]
                || !IsEmptyListPattern(empty) || !DistinctBindings(left, right) || !IndependentVariables([unused], left, right)
                || !MatchesVariables(outputs, [left, right])
                || ReadHeadSplitFrame(function) is not { } plan
                || plan.Predicate.Module != ListModuleNames.Module || plan.Predicate.Call.Function != ListModuleNames.Member
                || !MatchesVariables(plan.Predicate.Call.Arguments, [head, keys])
                || plan.Decision.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable t, Expr.Variable same,
                            Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable accumulator }, Expr.Call change]
                    } advance
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                    Body: Expr.Call skip
                }
                ]
                || !HasOrdinaryClosedTryTarget(advance) || advance.Function != function.Name
                || t.Name != tail.Name || same.Name != keys.Name || item.Name != head.Name || accumulator.Name != kept.Name
                || !MatchesVariables(change.Arguments, [head, rest]) || !BindActionCall(ref change)
                || !HasOrdinaryClosedTryTarget(skip) || skip.Function != function.Name
                || !MatchesVariables(skip.Arguments, [tail, keys, kept, rest]))
            {
                return null;
            }

            return new(
                plan,
                change,
                advance,
                skip
            );
        }

        private void EmitSavedAccumulatorTail(
            Expr.Call call,
            int tail,
            int frame,
            BeamSourceLocation at
        )
        {
            for (int x = 3; x > 0; x--)
            {
                ReloadOutgoingY(frame - x, x);
            }

            ReloadOutgoingY(tail, 0);
            EmitProtectedProjectionTail(call, frame, at);
        }

        private bool TryEmitSplitAccumulator(FunctionDefinition function, int failure)
        {
            if (ReadSplitAccumulator(function) is not { } plan)
            {
                return false;
            }

            int skip = Label();
            int empty = Label();
            var at = EmitHeadSplitPredicate(plan.Frame, empty);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, skip);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 4);
            ReloadOutgoingY(0, 0);
            var after = EmitBranchCall(plan.Change, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(plan.Advance, 4, after);

            Mark(skip);
            EmitSavedAccumulatorTail(
                plan.Skip,
                0,
                5,
                at
            );
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
