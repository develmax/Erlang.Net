using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CaughtProduct(Atom Class, Atom Result);

        private static CaughtProduct? ReadCaughtProduct(Expr.Try expression, HashSet<string> scope)
        {
            if (expression is not
                {
                    After: null,
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom kind },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable reason, Erlang.Pattern.Variable detail] },
                            var stack
                        ]
                            }],
                            Body: Expr.Tuple
                            {
                                Items: [
                            Expr.Literal { Value: Atom tag }, Expr.Tuple { Items: [Expr.Variable code, Expr.Variable text] }
                        ]
                            }
                        }]
                } || !IsEffectWildcard(stack) || code.Name != reason.Name || text.Name != detail.Name
                || !BindOnce(new HashSet<string>(scope, StringComparer.Ordinal), reason, detail))
            {
                return null;
            }

            return new(kind, tag);
        }

        private void EmitCaughtProduct(
            CaughtProduct clause,
            int handler,
            int frame,
            int propagate
        )
        {
            Mark(handler);
            EmitCaughtClass(frame - 1, clause.Class, propagate);
            EmitTupleArityGuard(1, 2, propagate);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(clause.Result);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(frame);
        }

        private sealed record BuiltStateOperand(int Tag, int Register, Term? Value = null);

        private sealed record ConstructedState(
            Atom Selector,
            Atom? Match,
            Expr.Call Compute,
            string? Module,
            Expr.Call? Measure,
            Atom Result,
            BuiltStateOperand[] Items
        );

        private sealed record PreparedState(
            Expr.Call Preprocess,
            string? Module,
            Expr.Call Protect,
            CaughtProduct Catch,
            ConstructedState Measured,
            ConstructedState Plain,
            Term Invalid,
            Term Default
        );

        private ConstructedState? ReadConstructedState(
            Clause branch,
            HashSet<string> outer,
            string selector,
            string source,
            string context,
            bool measured
        )
        {
            if (branch is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable status, Erlang.Pattern.Variable options] }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable mode, Right: Expr.Literal { Value: Atom key }
                        }, Right: var gate
                    },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable created, Value: Expr.RecordConstruction { Wildcard: null } state },
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable accepted, Expr.Variable result] }
                    ]
                    }
                } || !BindOnce(
                    new HashSet<string>(outer, StringComparer.Ordinal),
                    status,
                    options,
                    created
                )
                || mode.Name != selector || accepted.Name != options.Name || result.Name != created.Name)
            {
                return null;
            }

            Atom? expected = null;
            if (measured)
            {
                if (!IsDirectStateBif(gate, AutoImportNames.IsBinary, source))
                {
                    return null;
                }
            }
            else if (gate is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable keyInput, Right: Expr.Literal { Value: Atom name }
            } && keyInput.Name == source)
            {
                expected = name;
            }
            else
            {
                return null;
            }

            var operands = new List<BuiltStateOperand>();
            Expr.Call? compute = null;
            Expr.Call? measure = null;
            string? module = null;
            int frame = measured ? 4 : 3;
            foreach (var item in RecordExpressions.Create(state).Items)
            {
                if (item is Expr.Variable variable)
                {
                    int slot = variable.Name == status.Name ? frame - 1
                        : variable.Name == context ? frame - 2 : variable.Name == options.Name ? 0
                        : measured && variable.Name == source ? 1 : -1;
                    if (slot < 0)
                    {
                        return null;
                    }
                    operands.Add(new(YRegisterTag, slot));
                }
                else if (item is Expr.Call { Arguments: [Expr.Variable argument] } call)
                {
                    if (argument.Name == options.Name && compute is null && TryResolveOrdinaryCallTarget(call, out module))
                    {
                        compute = call;
                        operands.Add(new(XRegisterTag, 0));
                    }
                    else if (measured && measure is null && IsDirectStateBif(call, AutoImportNames.ByteSize, source))
                    {
                        measure = call;
                        operands.Add(new(XRegisterTag, 1));
                    }
                    else
                    {
                        return null;
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out var value))
                {
                    operands.Add(new(0, 0, value));
                }
                else
                {
                    return null;
                }
            }

            return compute is not null && (measure is not null) == measured
                ? new(
                    key,
                    expected,
                    compute,
                    module,
                    measure,
                    tag,
                    operands.ToArray()
                ) : null;
        }

        private PreparedState? ReadPreparedState(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Patterns: [_, Erlang.Pattern.Variable selector, Erlang.Pattern.Variable source, Erlang.Pattern.Variable format,
                            Erlang.Pattern.Variable options, Erlang.Pattern.Variable initial],
                    Guard: Expr.Call test, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable context,
                            Value: Expr.Call { Arguments: [Expr.Variable original] } prepare
                        },
                            Expr.Try
                        {
                            Body: Expr.Call { Module: null, DynamicRemote: false } protect,
                            Clauses: [var measured, var plain,
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var a, var b] }], Body: var invalid
                            }]
                        } attempt
                        ]
                    }
                } first,
                { Guard: null, Body: var fallback } other
                ] || !HasUnconditionalParameters(first) || !HasUnconditionalParameters(other)
                || !IsListGuard(test, initial.Name) || initial.Name != original.Name || !TryResolveOrdinaryCallTarget(prepare, out var module)
                || !MatchesVariables(
                    protect.Arguments,
                    selector,
                    source,
                    format,
                    options,
                    context
                )
                || !IsEffectWildcard(a) || !IsEffectWildcard(b)
                || !AttributeLiteral.TryNormalizeConstant(invalid, out var rejected)
                || !AttributeLiteral.TryNormalizeConstant(fallback, out var defaultValue)
                || !HasFixedTupleCallResult(protect, 2))
            {
                return null;
            }

            var names = first.Patterns.Cast<Erlang.Pattern.Variable>().Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            if (!BindOnce(names, context) || ReadCaughtProduct(attempt, names) is not { } caught
                || ReadConstructedState(
                    measured,
                    names,
                    selector.Name,
                    source.Name,
                    context.Name,
                    true
                ) is not { } left
                || ReadConstructedState(
                    plain,
                    names,
                    selector.Name,
                    source.Name,
                    context.Name,
                    false
                ) is not { } right)
            {
                return null;
            }

            return new(
                prepare,
                module,
                protect,
                caught,
                left,
                right,
                rejected,
                defaultValue
            );
        }

        private bool TryEmitPreparedState(FunctionDefinition function)
        {
            if (ReadPreparedState(function) is not { } plan)
            {
                return false;
            }

            int plain = Label();
            int invalid = Label();
            int handler = Label();
            int propagate = Label();
            int fallback = Label();
            owner.Op(IsList, LabelTag, fallback);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(6, 6);
            EmitFrameInitialization(5, 6, 0);
            for (int i = 4; i >= 1; i--)
            {
                SaveOutgoingX(i, 5 - i);
            }
            owner.MoveToX0(XRegisterTag, 5);
            var at = EmitBranchCall(plan.Preprocess with { Module = plan.Module }, location);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, 5);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            EmitFrameInitialization(1, 3);
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(plan.Protect, at);
            owner.Op(TryEnd, YRegisterTag, 5);
            EmitRangeProjection(0, 0, 5);
            EmitRangeProjection(0, 1, 2);
            Build(plan.Measured, plain);
            Mark(plain);
            Build(plan.Plain, invalid);
            Mark(invalid);
            owner.EmitConstant(plan.Invalid, 0);
            owner.EmitFrameReturn(6);
            EmitCaughtProduct(
                plan.Catch,
                handler,
                6,
                propagate
            );
            EmitPropagatedCatch(propagate);
            Mark(fallback);
            owner.EmitConstant(plan.Default, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void Build(ConstructedState branch, int fail)
            {
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.Operand(YRegisterTag, 4);
                owner.LiteralOperand(branch.Selector);
                owner.Op(branch.Match is null ? IsBinary : ExactEqualTest, LabelTag, fail);
                owner.Operand(YRegisterTag, 3);
                if (branch.Match is not null)
                {
                    owner.LiteralOperand(branch.Match);
                }

                int frame = branch.Measure is null ? 3 : 4;
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    4
                );
                if (branch.Measure is null)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        2,
                        YRegisterTag,
                        3
                    );
                }
                EmitRangeTrim(6 - frame, frame);
                ReloadOutgoingY(0, 0);
                EmitBranchCall(branch.Compute with { Module = branch.Module }, at);
                if (branch.Measure is { } size)
                {
                    EmitStateByteSize(
                        size,
                        1,
                        1,
                        1,
                        YRegisterTag
                    );
                }

                EmitOwnedRecordHeap(branch.Items.Length + 5, branch.Measure is null ? 1 : 2);
                owner.EmitTupleHeader(XRegisterTag, branch.Items.Length);
                foreach (var operand in branch.Items)
                {
                    if (operand.Value is { } value)
                    {
                        owner.LiteralOperand(value);
                    }
                    else
                    {
                        owner.Operand(operand.Tag, operand.Register);
                    }
                }
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(branch.Result);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            }
        }
    }
}
