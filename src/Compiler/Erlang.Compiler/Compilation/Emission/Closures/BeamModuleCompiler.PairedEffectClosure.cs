using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The captured context expires at the first nested call. Exchange
        // it with the live result so that the tuple inputs need no fourth slot.
        private bool TryEmitPairedEffectClosure(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not
                { SelfName: null, CaptureCount: 1, GuardFailure: not null, EntryPatternFailure: true }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                            Erlang.Pattern.Variable context],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable built, Value: Expr.Call
                                {
                                    Arguments: [
                                Expr.Variable parent, var constant, Expr.List
                                    {
                                        Tail: null, Items: [
                                    Expr.Tuple { Items: [Expr.Literal firstKey, var value] }]
                                    }]
                                } make
                            },
                            Expr.Call { Arguments: [Expr.Call prepare, Expr.Variable target] } link,
                            Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call project },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable second, Value: Expr.Call
                                {
                                    Arguments: [
                                Expr.Variable original, Expr.List
                                    {
                                        Tail: null, Items: [
                                    Expr.Tuple
                                        {
                                            Items: [Expr.Literal prefixKey, Expr.Binary
                                            {
                                                Operator: ErlangOperators.Append, Left: Expr.Literal prefix, Right: Expr.Binary
                                                { Operator: ErlangOperators.Append, Left: Expr.Variable item, Right: Expr.Literal suffix } inner
                                            } outer]
                                        },
                                    Expr.Tuple { Items: [Expr.Literal secondKey, Expr.Variable data] }]
                                    }]
                                } produce
                            },
                            .., Expr.Tuple result]
                        } sequence
                    }]
                || !DistinctBindings(
                    context,
                    left,
                    right,
                    built,
                    first,
                    second
                ) || parent.Name != context.Name
                || !MatchesVariables(prepare.Arguments, context) || target.Name != built.Name
                || !MatchesVariables(project.Arguments, built) || !MatchesVariables(result.Items, first, second)
                || original.Name != left.Name || item.Name != left.Name || data.Name != right.Name
                || !TryFoldSourceConstant(constant, out var literal)
                || !BindColumnCall(ref make) || !BindColumnCall(ref prepare) || !BindColumnCall(ref link)
                || !BindColumnCall(ref project) || !BindColumnCall(ref produce))
            {
                return false;
            }

            Expr.Binary? decorate = null;
            if (value is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable baseValue, Right: Expr.Literal } append
                && baseValue.Name == left.Name)
            {
                decorate = append;
            }
            else if (value is not Expr.Variable raw || raw.Name != left.Name)
            {
                return false;
            }

            var effects = new List<(Expr.Call Call, int Index, List<(int, Term)> Constants)>();
            foreach (var expression in sequence.Items.Skip(4).SkipLast(1))
            {
                if (expression is not Expr.Call call || !BindColumnCall(ref call))
                {
                    return false;
                }

                var literals = new List<(int, Term)>();
                int index = -1;
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    if (call.Arguments[i] is Expr.Variable argument && argument.Name == second.Name && index < 0)
                    {
                        index = i;
                    }
                    else if (TryFoldSourceConstant(call.Arguments[i], out var operand))
                    {
                        literals.Add((i, operand));
                    }
                    else
                    {
                        return false;
                    }
                }

                if (index < 0)
                {
                    return false;
                }
                effects.Add((call, index, literals));
            }

            const int pairCellWords = 3 + ConsHeapWords;
            int failure = Label();
            EmitTupleArityGuard(0, 2, failure);
            EmitFrameAllocation(2, 3, decorate is null ? pairCellWords : 0);
            SaveOutgoingX(1, 2);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            var at = location;
            if (decorate is not null)
            {
                owner.EmitConstant(((Expr.Literal)decorate.Right).Value, 1);
                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(FoldAppendCall(decorate), at);
                EmitOwnedRecordHeap(pairCellWords, 1);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(firstKey.Value);
            owner.Operand(decorate is null ? YRegisterTag : XRegisterTag, decorate is null ? 1 : 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            if (decorate is null)
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(literal, 1);
            }
            else
            {
                owner.EmitConstant(literal, 1);
                ReloadOutgoingY(2, 0);
            }

            at = EmitBranchCall(make, at);
            at = EmitReusedContextLookup(
                2,
                prepare,
                link,
                project,
                at
            );
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 0);
            owner.EmitConstant(suffix.Value, 1);
            at = EmitBranchCall(FoldAppendCall(inner), at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix.Value, 0);
            at = EmitBranchCall(FoldAppendCall(outer), at);
            EmitOwnedRecordHeap(2 * pairCellWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(secondKey.Value);
            owner.Operand(YRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefixKey.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            ReloadOutgoingY(1, 0);
            int frame = effects.Count == 0 ? 1 : 2;
            if (frame == 2)
            {
                owner.EmitSlotKills([1]);
            }
            EmitRangeTrim(3 - frame, frame);
            at = EmitBranchCall(produce, at);
            if (effects.Count > 0)
            {
                SaveOutgoingX(0, 0);
            }

            for (int i = 0; i < effects.Count; i++)
            {
                var effect = effects[i];
                if (i == 0)
                {
                    owner.EmitOrderedTailMoves(effect.Index == 0 ? [] : [(effect.Index, 0)], effect.Constants);
                }
                else
                {
                    owner.EmitOrderedTailMoves([], effect.Constants, [(effect.Index, 0)]);
                }
                at = EmitBranchCall(effect.Call, at);
            }

            EmitOwnedRecordHeap(3, frame == 1 ? 1 : 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, frame - 1), (frame == 1 ? XRegisterTag : YRegisterTag, 0));
            owner.EmitFrameReturn(frame);
            Mark(failure);
            EmitClosureFailureCall(1);

            return true;
        }

        private BeamSourceLocation EmitReusedContextLookup(
            int slot,
            Expr.Call prepare,
            Expr.Call link,
            Expr.Call project,
            BeamSourceLocation previous
        )
        {
            owner.Op(Swap, YRegisterTag, slot);
            owner.Operand(XRegisterTag, 0);
            var at = EmitBranchCall(prepare, previous);
            ReloadOutgoingY(slot, 1);
            at = EmitBranchCall(link, at);
            ReloadOutgoingY(slot, 0);
            owner.EmitSlotKills([slot]);

            return EmitBranchCall(project, at);
        }
    }
}
