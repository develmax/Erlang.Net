using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Sink the result field if only the success arm needs it. If both
        // arms use it, keep it in X2 while selecting on the tag in X1.
        private bool TryEmitTaggedProjectionExit(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Literal dispatch, Erlang.Pattern.Variable retained],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom yes }, Erlang.Pattern.Variable value] }],
                            Body: Expr.Variable returned
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom no }, Erlang.Pattern.Variable reason] }],
                            Body: Expr.Call
                            {
                                Function: AutoImportNames.Exit or AutoImportNames.Throw,
                                Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable input, ..] fields }]
                            } exit
                        }]
                    } decision
                },
                { Guard: null, Patterns: [_, Erlang.Pattern.Variable action, Erlang.Pattern.Variable data] } fallback]
                || !DistinctBindings(first, retained, value) || !IndependentVariables([reason], first, retained)
                || yes.Equals(no) || value.Name != returned.Name || input.Name != retained.Name
                || !MatchesVariables(query.Arguments, first, retained) || !BindActionCall(ref query)
                || !owner.ResolvesErlangBif(exit)
                || fields.Count != 2 && (fields is not [_, _, Expr.Variable detail] || detail.Name != reason.Name || IsWildcard(reason))
                || !HasUnconditionalParameters(fallback) || !DistinctBindings(action, data)
                || SkipDiscardedRegisterCaseLiterals(fallback.Body) is not Expr.Call forward
                || !MatchesVariables(forward.Arguments, action, data) || !HasOrdinaryClosedTryTarget(forward))
            {
                return false;
            }

            int success = Label();
            int error = Label();
            int other = Label();
            int invalid = Label();
            bool shared = fields.Count == 3;
            EmitColumnComparison(1, dispatch.Value, other);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(query, location);
            owner.EmitTupleCheck(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            if (shared)
            {
                owner.EmitTuplePart(0, 1, 2);
            }

            EmitLiteralBranches(
                1,
                invalid,
                (yes, success),
                (no, error)
            );
            Mark(success);
            if (shared)
            {
                owner.MoveToX0(XRegisterTag, 2);
            }
            else
            {
                owner.EmitTuplePart(0, 1, 0);
            }

            owner.EmitFrameReturn(1);
            Mark(error);
            EmitOwnedRecordHeap(fields.Count + 1, shared ? 3 : 0);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            if (shared)
            {
                owner.Operand(XRegisterTag, 2);
            }

            EmitProtectedProjectionTail(exit with
            {
                Module = ErlangModuleNames.Module
            }, 1, at);
            Mark(other);
            owner.EmitOrderedTailMoves([(0, 1), (1, 2)], []);
            EmitPreparedTail(forward, location);
            EmitBinaryCaseFailure(decision, invalid, 0);

            return true;
        }
    }
}
