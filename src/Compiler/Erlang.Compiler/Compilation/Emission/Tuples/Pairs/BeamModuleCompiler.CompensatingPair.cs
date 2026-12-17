using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The fallback of the outer case and a successful inner case
        // both return X0. Only the tagged arm must preserve its result
        // across the compensating call.
        internal bool TryEmitCompensatingPairCall(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable option],
                    Body: Expr.Case
                    {
                        Value: Expr.Call initial, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Literal { Value: Atom enter }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactNotEqual,
                                Left: Expr.Variable tested, Right: var excluded
                            },
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Call project },
                                        Expr.Case
                                {
                                    Value: Expr.Call apply, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                                        Body: Expr.Literal { Value: Atom success }
                                    },
                                    {
                                        Guard: null, Patterns: [AliasPattern alias],
                                        Body: Expr.Sequence { Items: [Expr.Call compensate, Expr.Variable payload] }
                                    }]
                                } choice]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }]
                    }
                }]
                || !TryReadPatternAlias(alias, out var carrier, out var shape)
                || shape is not Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom declined }, Erlang.Pattern.Variable reason]
                }
                || !DistinctBindings(
                    source,
                    option,
                    key,
                    carrier
                ) || carrier.Name != payload.Name
                || !IndependentVariables(
                    [reason],
                    source,
                    option,
                    key,
                    carrier
                ) || !DistinctBindings(source, option, other)
                || option.Name != tested.Name || !TryFoldSourceConstant(excluded, out var inactive)
                || !accepted.Equals(success)
                || other.Name != identity.Name
                || !MatchesVariables(initial.Arguments, source) || !BindColumnCall(ref initial)
                || !MatchesVariables(project.Arguments, source) || !BindColumnCall(ref project)
                || !MatchesVariables(apply.Arguments, key, option) || !BindColumnCall(ref apply)
                || !MatchesVariables(compensate.Arguments, key) || !BindColumnCall(ref compensate))
            {
                return false;
            }

            int scalar = Label();
            int done = Label();
            int invalid = Label();
            EmitBranchFrame(2, 0);
            var at = EmitBranchCall(initial, location);
            owner.EmitAtomTest(0, enter.Name, done);
            EmitColumnComparison(
                0,
                inactive,
                done,
                ExactNotEqualTest,
                YRegisterTag
            );

            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            at = EmitBranchCall(project, at);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 1);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(apply, at);

            // The tuple fields are reproduced unchanged. Keep the
            // original pair in the option's retired slot.
            SaveOutgoingX(0, 0);
            EmitTupleResponseSplit(scalar, declined, invalid);
            ReloadOutgoingY(1, 0);
            EmitRetainedCursorPayload(2);
            EmitBranchCall(compensate, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            Mark(scalar);
            owner.EmitAtomTest(0, accepted.Name, invalid);
            Mark(done);
            owner.EmitFrameReturn(2);
            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;
        }
    }
}
