using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedPairSelector(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key },
                        Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments.Count: 0 } select, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }], Body: Expr.Tuple original },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable choice], Body: Expr.Tuple
                            {
                                Items: [Expr.Call first, Expr.Call second]
                            }
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y],
                    Body: Expr.Tuple fallback
                }]
                || !DistinctBindings(left, right, choice) || !DistinctBindings(x, y)
                || !IsEffectWildcard(ignored) && !IndependentVariables([ignored], x, y)
                || !MatchesVariables(original.Items, left, right) || !MatchesVariables(fallback.Items, x, y)
                || !MatchesVariables(first.Arguments, choice, left) || !MatchesVariables(second.Arguments, choice, right)
                || !TryResolveOrdinaryCallTarget(select, out var target) || !HasOrdinaryClosedTryTarget(first)
                || !HasOrdinaryClosedTryTarget(second))
            {
                return false;
            }

            int bypass = Label();
            int mapped = Label();
            EmitColumnComparison(0, key, bypass);
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            var at = EmitBranchCall(select with
            {
                Module = target
            }, location);
            // Both mapping calls consume the selector. Keep its X copy for the
            // branch test and first call, and place the crossing value in Y.
            SaveOutgoingX(0, 0);
            EmitColumnComparison(0, marker, mapped);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 2), (YRegisterTag, 1));
            owner.EmitFrameReturn(3);

            Mark(mapped);
            ReloadOutgoingY(2, 1);
            EmitFrameInitialization(2, 3);
            at = EmitBranchCall(first, at);
            ReloadOutgoingY(0, 2);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 1);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(second, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            Mark(bypass);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 2));
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
