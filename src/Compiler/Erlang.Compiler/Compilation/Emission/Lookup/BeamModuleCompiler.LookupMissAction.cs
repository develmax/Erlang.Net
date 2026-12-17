using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitLookupMissAction(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var key, Expr.Variable input] } lookup,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple present],
                                Body: var immediate
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call build },
                                            Expr.Case
                                    {
                                        Value: Expr.Call apply,
                                        Clauses: [
                                        {
                                            Guard: null,
                                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, var unused] }],
                                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable original] }
                                        },
                                        {
                                            Guard: null,
                                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom bad }, Erlang.Pattern.Variable why] }],
                                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom unchanged }, Expr.Variable reason] }
                                        }]
                                    }]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(
                    source,
                    a,
                    b,
                    result,
                    why
                )
                || !(IsEffectWildcard(unused) || unused is Erlang.Pattern.Variable ignored && DistinctBindings(
                    source,
                    a,
                    b,
                    result,
                    ignored
                ))
                || !bad.Equals(unchanged) || bad.Equals(ok) || why.Name != reason.Name || original.Name != source.Name
                || source.Name != input.Name || !TryFoldSourceConstant(key, out var literal)
                || !TryFoldSourceConstant(immediate, out var answer)
                || !MatchesVariables(
                    build.Arguments,
                    source,
                    a,
                    b
                ) || !MatchesVariables(apply.Arguments, source, result)
                || !BindActionCall(ref build) || !BindActionCall(ref apply) || !BindActionCall(ref lookup)
                || !IsClosedLookup(lookup, absent))
            {
                return false;
            }

            int position = -1;
            Term? expected = null;
            for (int i = 0; i < present.Items.Count; i++)
            {
                if (IsEffectWildcard(present.Items[i]))
                {
                    continue;
                }
                if (position != -1 || present.Items[i] is not Erlang.Pattern.Literal field)
                {
                    return false;
                }

                position = i;
                expected = field.Value;
            }

            if (expected is null)
            {
                return false;
            }

            int miss = Label();
            int accepted = Label();
            int denied = Label();
            int invalidLookup = Label();
            int invalidAction = Label();
            EmitBranchFrame(3, 0);
            owner.EmitOrderedTailMoves([(1, 0)], [(0, literal)]);
            var at = EmitBranchCall(lookup, location);

            // keyfind returns false or a tuple. Only the atom reaches
            // the miss action. A tuple of another size still fails here.
            owner.Op(IsTuple, LabelTag, miss);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, invalidLookup);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, present.Items.Count);
            owner.EmitTuplePart(0, position, 1);
            owner.Op(ExactEqualTest, LabelTag, invalidLookup);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(expected);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(3);
            Mark(miss);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(0, 2);
            ReloadOutgoingY(2, 0);
            var built = EmitBranchCall(build, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 0);
            var done = EmitBranchCall(apply, built);
            owner.EmitTupleCheck(0, 2, invalidAction);
            owner.EmitTuplePart(0, 0, 1);
            EmitLiteralBranches(
                1,
                invalidAction,
                (ok, accepted),
                (bad, denied)
            );
            Mark(accepted);
            EmitOwnedRecordHeap(3, 0);
            EmitMessagePair(
                tag,
                YRegisterTag,
                2,
                0
            );
            owner.EmitFrameReturn(3);
            Mark(denied);
            owner.EmitFrameReturn(3);
            EmitBooleanCaseFailure(invalidLookup, at);
            EmitBooleanCaseFailure(invalidAction, done);

            return true;
        }

        private bool IsClosedLookup(Expr.Call lookup, Atom missing)
        {
            bool Known(Expr expression) => expression is Expr.Call { DynamicRemote: false } probe
                && HasKnownNonTupleResult(new EntryCall(
                    probe,
                    probe.Module,
                    [],
                    []
                ), missing);

            return Known(lookup) || HasFixedCallResult(lookup, Known);
        }
    }
}
