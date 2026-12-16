using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ReplyProduct(
            Term[] Prefix,
            Atom Tag,
            Term? Value,
            string? State
        )
        {
            internal int Arity => Prefix.Length + 1 + (State is null ? 0 : 1);
            internal int Words => Arity + 1 + 4 + ConsHeapWords;
        }

        private static ReplyProduct? ReadReplyProduct(Expr expression, string recipient, string? dynamic)
        {
            if (expression is not Expr.Tuple
                {
                    Items: [.., Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag }, Expr.Variable address, var response]
                        }], Tail: null
                    }]
                } tuple || address.Name != recipient)
            {
                return null;
            }

            var prefix = new List<Term>();
            string? state = null;
            foreach (var item in tuple.Items.SkipLast(1))
            {
                if (state is not null)
                {
                    return null;
                }
                if (item is Expr.Variable name)
                {
                    state = name.Name;
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out var term))
                {
                    prefix.Add(term);
                }
                else
                {
                    return null;
                }
            }

            Term? value = null;
            if (dynamic is null)
            {
                if (!AttributeLiteral.TryNormalizeConstant(response, out value))
                {
                    return null;
                }
            }
            else if (response is not Expr.Variable variable || variable.Name != dynamic)
            {
                return null;
            }

            return new ReplyProduct(
                prefix.ToArray(),
                tag,
                value,
                state
            );
        }

        private void EmitReplyProduct(
            ReplyProduct plan,
            int recipientTag,
            int recipient,
            int? slots
        )
        {
            // The dynamic payload, when present, is in X0. Retain X0 for a
            // returned state only if the payload is a constant.
            int list = plan.Value is not null && plan.State is not null ? 1 : 0;
            owner.EmitTupleHeader(XRegisterTag, 3, list);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(recipientTag, recipient);
            if (plan.Value is { } value)
            {
                owner.LiteralOperand(value);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, list), null, list);
            owner.EmitTupleHeader(XRegisterTag, plan.Arity);
            foreach (var constant in plan.Prefix)
            {
                owner.LiteralOperand(constant);
            }
            if (plan.State is not null)
            {
                owner.Operand(XRegisterTag, 1 - list);
            }
            owner.Operand(XRegisterTag, list);
            if (slots is int frame)
            {
                owner.EmitFrameReturn(frame);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitCorrelatedMapReply(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom request }, Erlang.Pattern.Variable recipient] },
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Literal { Value: Atom command }, Erlang.Pattern.Variable token,
                            Erlang.Pattern.Variable left, Erlang.Pattern.Variable right
                        ]
                    },
                        AliasPattern alias
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } call,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable result]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable changed,
                                    Value: Expr.Map
                                    {
                                        Base: Expr.Variable old, Fields: [
                                            { Exact: false, Key: Expr.Literal { Value: Atom added }, Value: Expr.Variable stored }
                                            ]
                                    }
                                },
                                        var accepted
                                    ]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var rejected }
                        ]
                    }
                },
                { Guard: null } fallback
            ] || !HasUnconditionalParameters(fallback) || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out var constant)
                || !TryReadPatternAlias(alias, out var state, out var pattern)
                || pattern is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable bound }] }
                || !DistinctBindings(
                    recipient,
                    token,
                    left,
                    right,
                    state,
                    result,
                    changed
                )
                || !DistinctBindings(
                    recipient,
                    token,
                    left,
                    right,
                    state,
                    other
                )
                || token.Name != bound.Name || left.Name != first.Name || right.Name != second.Name
                || old.Name != state.Name || stored.Name != result.Name || !TryResolveOrdinaryCallTarget(call, out var module)
                || ReadReplyProduct(accepted, recipient.Name, null) is not { } yes || yes.State != changed.Name
                || ReadReplyProduct(rejected, recipient.Name, other.Name) is not { State: null } no)
            {
                return false;
            }

            int miss = Label();
            int failed = Label();
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                0,
                request,
                2
            );
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                1,
                command,
                4
            );
            EmitMapTypeTest(2, failed);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                failed,
                (key, XRegisterTag, 3)
            );
            owner.EmitTuplePart(1, 1, 4);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            EmitFrameAllocation(3, 2);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.EmitTuplePart(1, 2, 0);
            owner.EmitTuplePart(1, 3, 1);
            EmitEntryCall(new EntryCall(
                call,
                module,
                [],
                []
            ));
            EmitSavedRecordField(1, 1, 1);
            owner.EmitRecordTest(
                miss,
                XRegisterTag,
                0,
                success,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitMapInstruction(
                false,
                0,
                0,
                2,
                1,
                sourceTag: YRegisterTag
            );
            owner.LiteralOperand(added);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(yes.Words, 2);
            EmitReplyProduct(
                yes,
                XRegisterTag,
                1,
                2
            );
            Mark(miss);
            EmitOwnedRecordHeap(no.Words, 2);
            EmitReplyProduct(
                no,
                XRegisterTag,
                1,
                2
            );
            Mark(failed);
            owner.EmitConstant(constant, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
