using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAliasedTailSelection(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 3 || function.Arity + 1 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern plain, var ignored, ..] direct,
                    Body: Expr.Call { Arguments: [Expr.Variable first, var constant, var initial, ..] } bypass
                },
                {
                    Guard: null, Patterns: [AliasPattern checkedTag, AliasPattern checkedRecord, ..] checkedArgs,
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable payload]
                            }],
                            Body: Expr.Call { Arguments: [Expr.Variable second, Expr.Variable result, var selected, ..] } finish
                        },
                        var fallback]
                    }
                }]
                || !TryReadPatternAlias(plain, out var left, out var leftTag)
                || leftTag is not Erlang.Pattern.Literal { Value: Atom a }
                || !TryReadPatternAlias(checkedTag, out var right, out var rightTag)
                || rightTag is not Erlang.Pattern.Literal { Value: Atom b } || a.Equals(b)
                || !TryReadPatternAlias(checkedRecord, out var record, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] fields }
                || fields.Skip(1).Any(item => !IsWildcard(item)) || !IsWildcard(ignored)
                || !IndependentVariables(direct.Skip(2)) || !IndependentVariables(checkedArgs.Skip(2))
                || first.Name != left.Name || second.Name != right.Name || result.Name != payload.Name
                || !TryFoldSourceConstant(constant, out var substitute) || !TryFoldSourceConstant(initial, out var start)
                || !TryFoldSourceConstant(selected, out var end)
                || !TryResolveOrdinaryCallTarget(query, out _) || !TryResolveOrdinaryCallTarget(bypass, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            var directTail = direct.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray();
            var retained = checkedArgs.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([left, .. directTail]) || !DistinctBindings([right, record, .. retained, payload])
                || !IsFreshIdentity(fallback, [right, record, .. retained])
                || !MatchesVariables(query.Arguments, record, retained[^1])
                || !MatchesVariables(finish.Arguments.Skip(3).ToArray(), retained)
                || !MatchesVariables(bypass.Arguments.Skip(3).ToArray(), directTail))
            {
                return false;
            }

            int checkedPath = Label();
            int propagate = Label();
            int simple = Label();
            int frame = retained.Length;
            EmitLiteralBranches(
                0,
                failure,
                (a, simple),
                (b, checkedPath)
            );
            Mark(checkedPath);
            EmitDetailRecordTest(
                1,
                fields.Count,
                tag,
                failure
            );
            EmitFrameAllocation(function.Arity, frame);
            for (int i = 0; i < frame; i++)
            {
                SaveOutgoingX(function.Arity - 1 - i, i);
            }
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                function.Arity - 1,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(query, location);
            owner.EmitCatchTagTest(0, accepted.Name, propagate);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitOrderedTailMoves(
                [],
                [(0, b), (2, end)],
                Enumerable.Range(0, frame).Select(i => (i + 3, frame - i - 1)).ToList()
            );
            EmitRetiredBranch(finish, frame, at);
            Mark(propagate);
            owner.EmitFrameReturn(frame);

            Mark(simple);
            owner.EmitConstant(substitute, 1);
            owner.EmitOrderedTailMoves(Enumerable.Range(2, frame).Select(i => (i + 1, i)).ToList(), [(2, start)]);
            EmitPreparedTail(bypass, location);

            return true;
        }
    }
}
