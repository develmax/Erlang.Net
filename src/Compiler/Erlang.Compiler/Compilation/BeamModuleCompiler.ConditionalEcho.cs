using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoxedArgumentCall(Expr.Call Call, Term[] Fixed);

        private sealed record ConditionalArgument(
            Expr.Case Decision,
            Expr.Call Test,
            Expr.Call Produce,
            BoxedArgumentCall Action,
            Term? Empty
        );

        private BoxedArgumentCall? ReadBoxedArgumentCall(Expr value, string selected, string key)
        {
            if (value is not Expr.Call
                {
                    Arguments: [Expr.Variable saved, .., Expr.List { Items: [Expr.Variable boxed], Tail: null }]
                } call
                || saved.Name != selected || boxed.Name != key || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            var arguments = new List<Term>();
            for (int i = 1; i < call.Arguments.Count - 1; i++)
            {
                if (!TryFoldSourceConstant(call.Arguments[i], out var constant))
                {
                    return null;
                }
                arguments.Add(constant);
            }

            return new(call, arguments.ToArray());
        }

        // A boolean case can discard the argument source or pass it through
        // the join together with a flag. Neither form assumes the selector
        // actually returns a boolean: retain the case_clause edge.
        private ConditionalArgument? ReadConditionalArgument(
            Expr.Case decision,
            HashSet<string> scope,
            string key,
            bool retained
        )
        {
            if (decision.Value is not Expr.Call { Arguments: [] } test
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || !TryResolveOrdinaryCallTarget(test, out _)
                || yes is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call { Arguments: [] } produce },
                        var apply,
                        ..] items
                }
                || items.Count != (retained ? 3 : 2) || !BindOnce(scope, bound)
                || !TryResolveOrdinaryCallTarget(produce, out _)
                || ReadBoxedArgumentCall(apply, bound.Name, key) is not { } action
                || !TryFoldSourceConstant(no, out var otherwise))
            {
                return null;
            }

            if (!retained)
            {
                return new(
                    decision,
                    test,
                    produce,
                    action,
                    null
                );
            }

            return items[^1] is Expr.Tuple
            {
                Items: [Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Expr.Variable echoed]
            } && echoed.Name == bound.Name
                && otherwise is TupleTerm { Items: [Atom { Name: ErlangBooleanAtoms.False }, var empty] }
                    ? new(
                        decision,
                        test,
                        produce,
                        action,
                        empty
                    ) : null;
        }

        private void EmitBoxedArgumentCall(
            BoxedArgumentCall plan,
            BeamSourceLocation previous,
            int keySlot,
            int? save = null,
            int? reload = null
        )
        {
            int last = plan.Call.Arguments.Count - 1;
            EmitOwnedRecordHeap(ConsHeapWords, reload.HasValue ? 0 : 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, keySlot), null, last);
            if (save is int retained)
            {
                SaveOutgoingX(0, retained);
            }

            int offset = reload.HasValue ? 1 : 0;
            foreach (int index in IndependentCallMoveOrder(plan.Fixed.Length + offset))
            {
                if (index == 0 && reload is int input)
                {
                    ReloadOutgoingY(input, 0);
                    continue;
                }

                int argument = index - offset;
                owner.EmitConstant(plan.Fixed[argument], argument + 1);
            }
            if (reload.HasValue)
            {
                EmitFrameInitialization(0, 2);
            }
            EmitBranchCall(plan.Call, previous);
        }

        private void EmitConditionalArgument(
            ConditionalArgument plan,
            BeamSourceLocation previous,
            int keySlot,
            int bad
        )
        {
            int present = Label();
            int absent = Label();
            var at = EmitBranchCall(plan.Test, previous);
            EmitAtomMatrixSelection(
                0,
                bad,
                [(Term.A(ErlangBooleanAtoms.False), absent), (Term.A(ErlangBooleanAtoms.True), present)]
            );
            Mark(present);
            at = EmitBranchCall(plan.Produce, at);
            EmitBoxedArgumentCall(
                plan.Action,
                at,
                keySlot,
                save: plan.Empty is null ? null : 1
            );
            if (plan.Empty is not { } empty)
            {
                Mark(absent);

                return;
            }

            int join = Label();
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 1, YRegisterTag);
            JumpTo(join);
            Mark(absent);
            owner.EmitConstant(empty, 0, YRegisterTag);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 1, YRegisterTag);
            Mark(join);
        }

        private static bool HasUniquePairTag(IReadOnlyList<Expr> exits, Atom expected)
        {
            bool witnessed = false;
            foreach (var exit in exits)
            {
                (int Width, Atom Tag)? row = exit switch
                {
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom first }, ..] } tuple =>
                        (tuple.Items.Count, first),
                    Expr.Literal { Value: TupleTerm { Items: [Atom tag, ..] } literal } =>
                        (literal.Items.Count, tag),
                    _ => null
                };

                if (row is not { } known || known.Width == 2 && !known.Tag.Equals(expected))
                {
                    return false;
                }
                witnessed |= known.Width == 2;
            }

            return witnessed;
        }

        private void EmitEchoedProduct(Atom tag, int key, Atom? reason = null)
        {
            owner.EmitTupleHeader(XRegisterTag, reason is null ? 2 : 3);
            owner.LiteralOperand(tag);
            if (reason is not null)
            {
                owner.LiteralOperand(reason);
            }
            owner.Operand(YRegisterTag, key);
        }

        private bool TryEmitConditionalEcho(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.SourceModule?.DeclaredNifs is { Count: > 0 }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable source],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, Erlang.Pattern.Variable retained] },
                                Value: Expr.Case decision
                            },
                        Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument, ..] } effect,
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable value,
                                Value: Expr.RecordAccess { Value: Expr.Variable input } field
                            },
                        Expr.Case
                            {
                                Value: Expr.Call probe,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable match]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                        Expr.If
                                        {
                                            Clauses: [
                                            { Patterns: [], Guard: Expr.Variable enabled, Body: var action },
                                            {
                                                Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                                Body: var empty
                                            }]
                                        },
                                        Expr.Tuple { Items: [Expr.Literal { Value: Atom returned }, Expr.Variable echo] }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable fallback }]
                            }]
                        }
                    }])
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                key,
                source,
                flag,
                retained,
                value,
                other
            )
                || argument.Name != key.Name || input.Name != source.Name || match.Name != key.Name
                || enabled.Name != flag.Name || echo.Name != key.Name || !returned.Equals(success)
                || fallback.Name != other.Name || !TryFoldSourceConstant(empty, out _)
                || !HasProvenRecordInput(
                    function,
                    1,
                    field.Name,
                    field.Arity
                )
                || !MatchesVariables(probe.Arguments, key, value)
                || ReadClosedLocalExits(probe) is not { } exits || !HasUniquePairTag(exits, success)
                || ReadConditionalArgument(
                    decision,
                    names,
                    key.Name,
                    true
                ) is not { } branch
                || ReadBoxedArgumentCall(action, retained.Name, key.Name) is not { } follow
                || !TryResolveOrdinaryCallTarget(effect, out _)
                    && !(effect is { Function: AutoImportNames.Spawn, Arguments.Count: 4 } && owner.ResolvesErlangBif(effect)))
            {
                return false;
            }

            var arguments = new List<Term>();
            foreach (var operand in effect.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(operand, out var constant))
                {
                    return false;
                }
                arguments.Add(constant);
            }

            int done = Label();
            int unchanged = Label();
            int bad = Label();
            EmitGeneralFrame(2, 2, 4);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            EmitConditionalArgument(
                branch,
                location,
                3,
                bad
            );

            foreach (int index in IndependentCallMoveOrder(effect.Arguments.Count))
            {
                if (index == 0)
                {
                    ReloadOutgoingY(3, 0);
                }
                else
                {
                    owner.EmitConstant(arguments[index - 1], index);
                }
            }

            var at = EmitBranchCall(effect, CallLocation(branch.Test, location));
            EmitSavedRecordField(2, field.Index, 1);
            EmitFrameInitialization(2, 3);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(probe, at);
            owner.Op(TestArity, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 3);
            owner.Op(ExactEqualTest, LabelTag, done);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            EmitBoxedArgumentCall(
                follow,
                at,
                3,
                reload: 0
            );
            Mark(done);
            EmitOwnedRecordHeap(3, 0);
            EmitEchoedProduct(success, 3);
            owner.EmitFrameReturn(4);
            Mark(unchanged);
            owner.EmitFrameReturn(4);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(branch.Decision));

            return true;
        }
    }
}
