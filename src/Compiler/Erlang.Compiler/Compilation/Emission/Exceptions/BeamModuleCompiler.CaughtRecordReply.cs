using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The list pattern dominates the first side effect. The inner
        // catch protects only the producer. A failed record update must
        // escape that catch and identify the payload, not the outer pair.
        private bool TryEmitCaughtRecordReply(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: null
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call effect,
                            Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable parameter] } read },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable state]
                                }],
                                Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom updated }, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable record,
                                        Fields: [{ Index: var index, Value: Expr.Variable retained }]
                                    } update]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Variable reason]
                                }],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom rejectTag }, Expr.Variable error] }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable other],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom fallback }, Expr.Variable unexpected] }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(first, second, state) || !DistinctBindings(first, second, reason)
                || !DistinctBindings(first, second, other) || state.Name != record.Name || reason.Name != error.Name
                || other.Name != unexpected.Name || success.Equals(rejected) || !BindColumnCall(ref read)
                || update.Arity >= RecordUpdateArityLimit || index < 1 || index >= update.Arity
                || !(parameter.Name == first.Name && retained.Name == second.Name
                    || parameter.Name == second.Name && retained.Name == first.Name))
            {
                return false;
            }

            if (effect is { Function: AutoImportNames.ProcessFlag, Arguments.Count: 2 } && owner.ResolvesErlangBif(effect))
            {
                effect = effect with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindColumnCall(ref effect))
            {
                return false;
            }

            var constants = new List<(int Destination, Term Value)>();
            foreach (var argument in effect.Arguments)
            {
                if (!TryFoldSourceConstant(argument, out var value))
                {
                    return false;
                }

                constants.Add((constants.Count, value));
            }

            int handler = Label();
            int accept = Label();
            int reject = Label();
            int otherwise = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(4, 3);
            EmitFrameInitialization(2, 3);
            SaveOutgoingX(parameter.Name == first.Name ? 1 : 3, 0);
            SaveOutgoingX(retained.Name == first.Name ? 1 : 3, 1);
            owner.EmitOrderedTailMoves([], constants);
            var previous = EmitBranchCall(effect, location);
            EnterCatch(2, handler);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            EmitBranchCall(read, previous);
            EndCatch(2, handler);

            owner.EmitTupleCheck(0, 2, otherwise);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            var branches = new[] { (Key: success, Target: accept), (Key: rejected, Target: reject) }
                .OrderBy(pair => pair.Key, AtomDispatchOrder).ToArray();
            EmitAtomMatrixSelection(1, otherwise, branches);
            foreach (var branch in branches.Reverse())
            {
                Mark(branch.Target);
                if (branch.Target == accept)
                {
                    owner.EmitRecordTest(
                        invalid,
                        XRegisterTag,
                        2,
                        Term.A(update.Name),
                        update.Arity
                    );
                    EmitOwnedRecordHeap(update.Arity + 1 + 3, 3);
                    EmitOwnedRecordUpdate(
                        update.Arity,
                        XRegisterTag,
                        2,
                        0,
                        [(index, YRegisterTag, 1, null)]
                    );
                    EmitResultWrapper(updated, XRegisterTag, 0);
                }
                else
                {
                    EmitOwnedRecordHeap(3, 3);
                    EmitResultWrapper(rejectTag, XRegisterTag, 2);
                }

                owner.EmitFrameReturn(3);
            }

            Mark(otherwise);
            EmitOwnedRecordHeap(3, 1);
            EmitResultWrapper(fallback, XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(invalid);
            if (update.FailureSourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            }

            owner.Op(BadRecord, XRegisterTag, 2);

            return true;
        }
    }
}
