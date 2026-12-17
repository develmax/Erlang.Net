using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Split tuple/scalar first so an identity arm can return X0
        // unchanged. Keep the full value for all unmatched case exits.
        private bool TryEmitProtectedRetryDispatch(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Atom selected }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var parameter, Expr.Variable forwarded] } first,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }],
                            Body: Expr.Literal identity
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal reason]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [var effect,
                                        Expr.Call { Arguments: [var again, Expr.Variable delayed] } retry]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom same }, var rest]
                            }], Body: var alternative
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable or Erlang.Pattern.Any,
                        Erlang.Pattern.Literal { Value: Atom bypass }], Body: var direct
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable argument, Erlang.Pattern.Variable receiver],
                    Body: Expr.Try attempt
                }]
                || !DistinctBindings(input) || !DistinctBindings(argument, receiver)
                || selected.Equals(bypass) || !success.Equals(identity.Value) || !tag.Equals(same)
                || rest is not (Erlang.Pattern.Any or Erlang.Pattern.Variable)
                || rest is Erlang.Pattern.Variable bound && bound.Name == input.Name
                || input.Name != forwarded.Name || input.Name != delayed.Name
                || !TryFoldSourceConstant(parameter, out var key) || !TryFoldSourceConstant(again, out var nextKey)
                || !TryFoldSourceConstant(alternative, out var ignored) || !TryFoldSourceConstant(direct, out var immediate)
                || !BindActionCall(ref first) || !BindActionCall(ref retry))
            {
                return false;
            }

            if (effect is Expr.Match discard && IsEffectWildcard(discard.Pattern))
            {
                effect = discard.Value;
            }
            if (effect is not Expr.Call { Arguments: [] } reset || !BindActionCall(ref reset)
                || PlanProviderApply(attempt, receiver, argument) is not { } emitHandler)
            {
                return false;
            }

            int process = Label();
            int ignore = Label();
            int scalar = Label();
            int skip = Label();
            int handle = Label();
            int unmatched = Label();

            // AnnotateProvenAtomEntryOperands adds the entry type only for
            // a closed, atom-producing set of callers.
            EmitLiteralBranches(
                1,
                handle,
                (selected, process),
                (bypass, skip)
            );
            Mark(process);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitOrderedTailMoves([(1, 0)], [(0, key)]);
            var at = EmitBranchCall(first, location);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                unmatched,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, ignore);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(reason.Value);
            var here = EmitBranchCall(reset, at);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(nextKey, 0);
            EmitBranchTail(retry, 1, here);

            Mark(ignore);
            owner.EmitConstant(ignored, 0);
            owner.EmitFrameReturn(1);
            Mark(scalar);
            owner.EmitAtomTest(0, success.Name, unmatched);
            owner.EmitFrameReturn(1);

            Mark(skip);
            owner.EmitLiteralReturn(immediate);
            Mark(handle);
            emitHandler();
            Mark(unmatched);
            EmitCaseEnd(at);

            return true;
        }
    }
}
