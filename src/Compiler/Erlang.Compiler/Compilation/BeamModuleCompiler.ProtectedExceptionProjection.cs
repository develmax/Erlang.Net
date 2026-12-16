using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedExceptionProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity >= FirstReservedXRegister
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Try
                    {
                        Body: Expr.Call operation, After: null, Clauses.Count: 0,
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom category },
                                        Erlang.Pattern.Variable reason, Erlang.Pattern.Variable stack]
                            }],
                            Body: Expr.Try
                            {
                                Body: Expr.Call project, After: null,
                                Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable output],
                                        Body: Expr.Call
                                        {
                                            Arguments: [var kind, Expr.Tuple { Items: [.., Expr.Variable value] } result,
                                                Expr.Variable trace]
                                        } wrap
                                    }],
                                Catches: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var x, var y, var z] }],
                                        Body: Expr.Call { Arguments: [var otherKind, Expr.Variable original, Expr.Variable prior] } rethrow
                                    }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom alternative }, AliasPattern alias, var skip]
                            }],
                            Body: Expr.Variable saved
                        }
                            ]
                    }
                } row
                ]
                || row.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable) || !HasOrdinaryClosedTryTarget(operation)
                || !MatchesVariables(operation.Arguments, row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(project.Arguments, [reason, stack]) || !HasOrdinaryClosedTryTarget(project)
                || wrap is not { DynamicRemote: false, Module: ErlangModuleNames.Module, Function: ErlangRaiseBifNames.Raise }
                || rethrow is not { DynamicRemote: false, Module: ErlangModuleNames.Module, Function: ErlangRaiseBifNames.Raise }
                || !TryFoldSourceConstant(kind, out var first) || !TryFoldSourceConstant(otherKind, out var second)
                || value.Name != output.Name || trace.Name != stack.Name || original.Name != reason.Name || prior.Name != stack.Name
                || !IsEffectWildcard(x) || !IsEffectWildcard(y) || !IsEffectWildcard(z)
                || category.Equals(alternative) || !IsEffectWildcard(skip)
                || !TryReadPatternAlias(alias, out var binding, out var shape) || binding.Name != saved.Name
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple tuple] })
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. args, reason, stack, output]) || !DistinctBindings([.. args, binding])
                || !IndependentVariables(tuple.Items.OfType<Erlang.Pattern.Variable>(), [.. args, binding]))
            {
                return false;
            }

            int field = -1;
            Atom? expected = null;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is Erlang.Pattern.Variable)
                {
                    continue;
                }

                if (field >= 0 || tuple.Items[i] is not Erlang.Pattern.Literal { Value: Atom constant })
                {
                    return false;
                }

                field = i;
                expected = constant;
            }

            var prefix = new List<Term>();
            foreach (var expression in result.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(expression, out var literal))
                {
                    return false;
                }

                prefix.Add(literal);
            }

            if (expected is null || AtomDispatchOrder.Compare(category, alternative) >= 0)
            {
                return false;
            }

            int caught = Label();
            int match = Label();
            int handled = Label();
            int failed = Label();
            int propagate = Label();
            const int token = 2;
            const int frame = token + 1;
            EmitFrameAllocation(function.Arity, frame);
            EmitFrameInitialization(0, token);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, caught);
            var at = EmitBranchCall(operation, location);
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitFrameReturn(frame);

            Mark(caught);
            owner.Op(TryCase, YRegisterTag, token);
            SaveOutgoingX(1, 1);
            EmitAtomMatrixSelection(
                0,
                propagate,
                [(category, handled), (alternative, match)],
                AtomTypeBits
            );

            // Keep the raw trace in X2 until the class and payload match.
            Mark(match);
            EmitDetailRecordTest(
                1,
                2,
                tag,
                propagate
            );
            owner.EmitTuplePart(1, 1, 0);
            EmitTupleArityGuard(0, tuple.Items.Count, propagate);
            owner.EmitTuplePart(0, field, 0);
            owner.EmitAtomTest(0, expected.Name, propagate);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(frame);

            // The nested try covers only the projection. Neither raise call
            // can transfer control back into the handler.
            Mark(handled);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, failed);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(project, at);
            owner.Op(TryEnd, YRegisterTag, token);
            EmitOwnedRecordHeap(result.Items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count, 1);
            foreach (var literal in prefix)
            {
                owner.LiteralOperand(literal);
            }

            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 2);
            owner.EmitConstant(first, 0);
            EmitProtectedProjectionTail(wrap, frame, at);
            Mark(failed);
            owner.Op(TryCase, YRegisterTag, token);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(second, 0);
            EmitProtectedProjectionTail(rethrow, frame, owner.lastEmittedLine);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }
    }
}
