using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record GuardedCallbackProduct(
            Expr.Apply Apply,
            Term Reject,
            Term Crash,
            Term? Wrap,
            Expr.Call? Compute,
            SortedDictionary<Atom, Term?>? Options
        );

        private sealed record ProtectedArityPlan(
            Expr.Case Decision,
            Expr.Call Lookup,
            GuardedCallbackProduct Unary,
            GuardedCallbackProduct Binary
        );

        private ProtectedArityPlan? ReadProtectedArityPlan(
            Expr.Case decision,
            Erlang.Pattern.Variable payload,
            Erlang.Pattern.Variable context,
            HashSet<string> bound
        )
        {
            if (decision is not { Value: Expr.Call lookup, Clauses: [var first, var second] }
                || !MatchesVariables(lookup.Arguments, context) || !BindActionCall(ref lookup)
                || ReadGuardedCallbackProduct(
                    first,
                    payload,
                    bound,
                    1
                ) is not { } unary
                || ReadGuardedCallbackProduct(
                    second,
                    payload,
                    bound,
                    2
                ) is not { } binary
                || !unary.Reject.Equals(binary.Reject))
            {
                return null;
            }

            return new(
                decision,
                lookup,
                unary,
                binary
            );
        }

        // Only the apply and argument preparation lie inside each try. The
        // success clauses and the catch products must remain outside it.
        private GuardedCallbackProduct? ReadGuardedCallbackProduct(
            Clause row,
            Erlang.Pattern.Variable payload,
            HashSet<string> bound,
            int arity
        )
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable callback],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Apply { Function: Expr.Variable callee } apply,
                        Clauses: [
                            var success,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable bad],
                            Body: Expr.Tuple
                            {
                                Items: [var rejection, Expr.List
                                {
                                    Tail: null, Items: [
                                    Expr.Variable original, Expr.Variable returned
                                ]
                                }]
                            }
                        }
                        ],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Variable category, Erlang.Pattern.Variable reason, var trace
                            ]
                                }],
                                Body: Expr.Tuple
                                {
                                    Items: [var error, Expr.List
                                    {
                                        Tail: null, Items: [
                                Expr.Variable caught, Expr.Tuple exception
                            ]
                                    }]
                                }
                            }]
                    }
                }
                || ReadEntryFunctionArityGuard(row, row.Guard) is not { Register: 0 } check || check.Arity.Value != arity
                || callback.Name != callee.Name || bound.Contains(callback.Name) || IsWildcard(callback)
                || apply.Arguments.Count != arity || apply.Arguments[0] is not Expr.Variable arg || arg.Name != payload.Name
                || original.Name != payload.Name || returned.Name != bad.Name || caught.Name != payload.Name
                || !Fresh(bad) || !Fresh(category, reason)
                || !AttributeLiteral.TryNormalizeConstant(rejection, out Term reject)
                || !AttributeLiteral.TryNormalizeConstant(error, out Term crash))
            {
                return null;
            }

            if (arity == 1)
            {
                if (trace is not Erlang.Pattern.Variable stack || !Fresh(category, reason, stack)
                    || !MatchesVariables(
                        exception.Items,
                        category,
                        reason,
                        stack
                    )
                    || success is not
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                        Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var left, Right: var right },
                        Body: Expr.Tuple output
                    }
                    || !Fresh(first, second) || !IsPairOfListTests(
                        left,
                        right,
                        first,
                        second
                    )
                    || !MatchesVariables(output.Items, first, second))
                {
                    return null;
                }

                return new(
                    apply,
                    reject,
                    crash,
                    null,
                    null,
                    null
                );
            }

            if (!IsEffectWildcard(trace) || !MatchesVariables(exception.Items, category, reason)
                || success is not
                {
                    Patterns: [Erlang.Pattern.Variable result],
                    Guard: Expr.Binary { Operator: ErlangOperators.OrElse, Left: var list, Right: var binary },
                    Body: Expr.Tuple { Items: [var tag, Expr.List { Tail: null, Items: [Expr.Variable value] }] }
                }
                || !Fresh(result) || result.Name != value.Name || !IsDirectStateBif(list, AutoImportNames.IsList, result.Name)
                || !IsDirectStateBif(binary, AutoImportNames.IsBinary, result.Name)
                || !AttributeLiteral.TryNormalizeConstant(tag, out Term wrap)
                || apply.Arguments[1] is not Expr.Map { Base: null } map)
            {
                return null;
            }

            var values = new SortedDictionary<Atom, Term?>(MapKeyOrder);
            Expr.Call? compute = null;
            foreach (var field in map.Fields)
            {
                if (field.Exact || field.Key is not Expr.Literal { Value: Atom key } || values.ContainsKey(key))
                {
                    return null;
                }

                if (field.Value is Expr.Call { Arguments.Count: 0 } call && compute is null && BindActionCall(ref call))
                {
                    compute = call;
                    values.Add(key, null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(field.Value, out Term constant))
                {
                    values.Add(key, constant);
                }
                else
                {
                    return null;
                }
            }

            return compute is null ? null : new(
                apply,
                reject,
                crash,
                wrap,
                compute,
                values
            );

            bool Fresh(params Erlang.Pattern.Variable[] names) =>
                DistinctBindings(names) && names.All(name => !bound.Contains(name.Name) && name.Name != callback.Name);
        }

        private bool IsPairOfListTests(
            Expr left,
            Expr right,
            Erlang.Pattern.Variable first,
            Erlang.Pattern.Variable second
        ) =>
            IsDirectStateBif(left, AutoImportNames.IsList, first.Name)
            && IsDirectStateBif(right, AutoImportNames.IsList, second.Name);

        // Both callbacks produce pairs. Share the validation failure and
        // continue with the product in X0 without a redundant badmatch.
        private void EmitProtectedArityPlan(
            ProtectedArityPlan plan,
            int payload,
            int context,
            int saved,
            int token,
            int join,
            int rejected
        )
        {
            int unaryCatch = Label();
            int two = Label();
            int binaryTest = Label();
            int wrap = Label();
            int invalid = Label();
            int binaryCatch = Label();
            owner.MoveToX0(XRegisterTag, context);
            var at = EmitBranchCall(plan.Lookup, location);
            SaveOutgoingX(0, saved);
            CheckCallbackArity(1, two);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, unaryCatch);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitFrameInitialization(saved, saved + 1);
            owner.MoveToX0(YRegisterTag, payload);
            EmitUnaryInvocation(plan.Unary.Apply, true, ref at);
            owner.Op(TryEnd, YRegisterTag, token);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                invalid
            );
            for (int i = 0; i < 2; i++)
            {
                owner.EmitTuplePart(0, i, 1);
                EmitProjectionTest(IsList, 1, invalid);
            }

            JumpTo(join);
            Mark(unaryCatch);
            CatchProduct(plan.Unary.Crash, true);
            JumpTo(join);
            Mark(two);
            CheckCallbackArity(2, rejected);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, binaryCatch);
            var options = plan.Binary.Options!;
            at = EmitBranchCall(plan.Binary.Compute!, CallLocation(plan.Lookup, location));
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                options.Count,
                1
            );
            foreach (var (key, value) in options)
            {
                owner.LiteralOperand(key);
                if (value is null)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(value);
                }
            }

            ReloadOutgoingY(saved, 2);
            EmitFrameInitialization(saved, saved + 1);
            owner.MoveToX0(YRegisterTag, payload);
            owner.EmitArithmeticLine(plan.Binary.Apply.SourceLine, ref at);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTypedRegister(2, FunTypeBits);
            owner.Op(TryEnd, YRegisterTag, token);
            EmitProjectionTest(IsList, 0, binaryTest);
            JumpTo(wrap);
            Mark(binaryTest);
            EmitProjectionTest(IsBinary, 0, invalid);
            Mark(wrap);
            EmitLiteralListProduct(plan.Binary.Wrap!, 1, (XRegisterTag, 0));
            JumpTo(join);
            Mark(invalid);
            EmitLiteralListProduct(
                plan.Unary.Reject,
                1,
                (YRegisterTag, payload),
                (XRegisterTag, 0)
            );
            JumpTo(join);
            Mark(binaryCatch);
            CatchProduct(plan.Binary.Crash, false);

            void CheckCallbackArity(int arity, int failure)
            {
                owner.Op(IsFunctionWithArity, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(Term.I(arity));
            }

            void CatchProduct(Term reason, bool trace)
            {
                owner.Op(TryCase, YRegisterTag, token);
                if (trace)
                {
                    // try_case kills the handler token. Its slot can now
                    // hold the reason across the stacktrace allocation.
                    SaveOutgoingX(0, saved);
                    SaveOutgoingX(1, token);
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.instructions.WriteByte(BuildStacktrace);
                }

                int width = trace ? 3 : 2;
                EmitOwnedRecordHeap(width + 1 + 2 * ConsHeapWords + 3, trace ? 1 : 2);
                if (trace)
                {
                    owner.EmitTagMatchTuple(
                        0,
                        (YRegisterTag, saved),
                        (YRegisterTag, token),
                        (XRegisterTag, 0)
                    );
                }
                else
                {
                    owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
                }

                EmitFormatCons(
                    XRegisterTag,
                    0,
                    null,
                    0,
                    0
                );
                EmitFormatCons(
                    YRegisterTag,
                    payload,
                    XRegisterTag,
                    0,
                    0
                );
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
