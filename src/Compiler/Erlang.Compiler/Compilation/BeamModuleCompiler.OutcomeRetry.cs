using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The generic generator keeps its is_nil/bad_generator edge.
        // Remove it only if every entry, including the loop back edge,
        // is known to carry a nil-terminated list.
        private bool TryEmitOutcomeListEffect(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (!CanEmitClosedTryTuple(function) || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.HasNilTerminatedMapperResult || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Call repeat] }
                },
                { Guard: null, Patterns: [var nil], Body: var done },
                { Guard: null, Patterns: [Erlang.Pattern.Variable] }
                ]
                || !DistinctBindings(head, tail) || !IsEmptyListPattern(nil) || !IsNilExpression(done)
                || !MatchesVariables(effect.Arguments, head) || !BindActionCall(ref effect)
                || !MatchesVariables(repeat.Arguments, tail) || repeat.Module is not null || repeat.DynamicRemote
                || repeat.Function != function.Name || !entries.TryGetValue(signature, out int entry)
                || owner.ReadOutcomeRows()?.Proves(signature, 0, nonempty: false) != true)
            {
                return false;
            }

            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitBranchCall(effect, location);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, 1, 1);
            Mark(end);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitResultAfterAction(
            Expr.Call action,
            Atom tag,
            bool retained,
            BeamSourceLocation previous
        )
        {
            EmitBranchCall(action, previous);
            int frame = retained ? 1 : 0;
            EmitOwnedRecordHeap(3, retained ? 0 : 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(retained ? YRegisterTag : XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitOutcomeRetry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable source, Erlang.Pattern.Variable list, Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call count, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Literal expected], Guard: { } guard,
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Call finish] }
                        },
                        {
                            Patterns: [Erlang.Pattern.Literal same], Guard: null,
                            Body: Expr.Sequence
                            {
                                Items: [var discard,
                                    Expr.Tuple { Items: [Expr.Literal { Value: Atom failure }, Expr.Variable reason] }]
                            }
                        },
                        {
                            Patterns: [var any], Guard: null,
                            Body: Expr.Case
                            {
                                Value: Expr.Call next, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom complete }, var unused,
                                                    Erlang.Pattern.Variable cursor, Erlang.Pattern.Variable updated]
                                    }],
                                    Body: Expr.Call advance
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom issue },
                                                    Erlang.Pattern.Variable why, Erlang.Pattern.Variable current]
                                    }],
                                    Body: Expr.Call retry
                                }]
                            } decision
                        }]
                    }
                }]
                || !DistinctBindings(
                    source,
                    list,
                    state,
                    cursor,
                    updated
                )
                || !DistinctBindings(
                    source,
                    list,
                    state,
                    why,
                    current
                )
                || !IndependentVariables(
                    [unused],
                    source,
                    list,
                    state,
                    cursor,
                    updated
                )
                || !IsEffectWildcard(any) || expected.Value is not (Atom or Integer) || !expected.Value.Equals(same.Value)
                || ReadSelectorAtom(guard, state) is not { } marker || reason.Name != state.Name
                || !MatchesVariables(count.Arguments, source) || !BindActionCall(ref count)
                || !MatchesVariables(finish.Arguments, list) || !BindActionCall(ref finish)
                || UnwrapWildcardMatch(discard) is not Expr.Call cleanup
                || !MatchesVariables(cleanup.Arguments, list) || !BindActionCall(ref cleanup)
                || !MatchesVariables(next.Arguments, source, list) || !HasOrdinaryClosedTryTarget(next)
                || !MatchesVariables(
                    advance.Arguments,
                    cursor,
                    updated,
                    state
                ) || !BindActionCall(ref advance)
                || !MatchesVariables(
                    retry.Arguments,
                    current,
                    list,
                    why
                ) || !BindActionCall(ref retry)
                || owner.ReadOutcomeRows() is not { } facts
                || !facts.ReturnsOnlyRows((next.Function, 2), (4, complete), (3, issue)))
            {
                return false;
            }

            int rejected = Label();
            int more = Label();
            int accepted = Label();
            int error = Label();
            int unknown = Label();
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var at = EmitBranchCall(count, location);
            EmitColumnComparison(0, expected.Value, more);
            if (facts.ReadProjectionType((function.Name, function.Arity), 2) == (AtomTypeBits | TupleTypeBits))
            {
                owner.Op(ExactEqualTest, LabelTag, rejected);
                owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits, registerTag: YRegisterTag);
                owner.LiteralOperand(marker);
            }
            else
            {
                EmitColumnComparison(
                    0,
                    marker,
                    rejected,
                    tag: YRegisterTag
                );
            }

            ReloadOutgoingY(1, 0);
            EmitRangeTrim(3, 0);
            EmitResultAfterAction(
                finish,
                success,
                false,
                at
            );
            Mark(rejected);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitResultAfterAction(
                cleanup,
                failure,
                true,
                at
            );

            Mark(more);
            owner.EmitOrderedTailMoves(
                [],
                [],
                [(1, 1), (0, 2)],
                [2]
            );
            at = EmitBranchCall(next, at);
            owner.EmitKnownTupleArities(unknown, [(3, error), (4, accepted)]);
            Mark(accepted);
            owner.EmitTuplePart(0, 2, 1);
            owner.EmitTuplePart(0, 3, 0);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], [], [(2, 0)]);
            EmitPreparedFrameTail(new EntryCall(
                advance,
                advance.Module,
                [],
                []
            ), at, 3);
            Mark(error);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            ReloadOutgoingY(1, 1);
            EmitPreparedFrameTail(new EntryCall(
                retry,
                retry.Module,
                [],
                []
            ), at, 3);
            Mark(unknown);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
