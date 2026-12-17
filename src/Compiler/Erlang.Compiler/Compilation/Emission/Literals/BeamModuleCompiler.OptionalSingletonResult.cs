using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitOptionalSingletonResult(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: null
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Call effect,
                                Expr.Match { Pattern: Erlang.Pattern.Variable before, Value: var constant },
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable after,
                                Value: Expr.Case
                                {
                                    Value: Expr.Call test,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                        Body: Expr.List
                                        {
                                            Items: [Expr.Call { Arguments: [var initial, Expr.Variable a, Expr.Variable b] } make],
                                            Tail: null
                                        }
                                    },
                                    { Guard: null, Patterns: [var wildcard], Body: var empty }]
                                }
                            },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple payload] }]
                        }
                    }]
                || !DistinctBindings(
                    first,
                    second,
                    before,
                    after
                ) || !MatchesVariables(payload.Items, before, after)
                || !TryFoldSourceConstant(constant, out var saved) || !IsEffectWildcard(wildcard) || !IsNilExpression(empty)
                || a.Name != first.Name || b.Name != second.Name || !MatchesVariables(test.Arguments, second)
                || !HasBooleanExit(test, []) || !BindActionCall(ref test) || !BindActionCall(ref effect)
                || !BindActionCall(ref make) || effect.Arguments.Count >= FirstReservedXRegister)
            {
                return false;
            }

            if (initial is Expr.Match { Pattern: Erlang.Pattern.Variable temp, Value: var source })
            {
                if (!DistinctBindings(
                    first,
                    second,
                    before,
                    after,
                    temp
                ))
                {
                    return false;
                }

                initial = source;
            }

            if (initial is not Expr.Call getter || !IsImmediateBif(getter))
            {
                return false;
            }

            var constants = new List<(int Destination, Term Value)>();
            for (int i = 0; i < effect.Arguments.Count; i++)
            {
                if (!TryFoldSourceConstant(effect.Arguments[i], out var argument))
                {
                    return false;
                }

                constants.Add((i, argument));
            }

            int singleton = Label();
            int join = Label();
            EmitProjectList(
                0,
                1,
                2,
                failure
            );
            EmitProjectList(
                2,
                3,
                2,
                failure
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.EmitOrderedTailMoves([], constants);
            var at = EmitBranchCall(effect, location);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(test, at);

            // Negating the branch is legal only with a proof for all
            // normal exits of the predicate. The common result remains
            // live in X0 and the tuple literal is only needed at the join.
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, singleton);
            owner.EmitConstant(Nil.Value, 0);
            JumpTo(join);
            Mark(singleton);
            EmitNullaryValue(getter, 0);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(0, 2);
            EmitBranchCall(make, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            Mark(join);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(saved);
            owner.Operand(XRegisterTag, 0);
            EmitWrappingPair(tag, 0);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
