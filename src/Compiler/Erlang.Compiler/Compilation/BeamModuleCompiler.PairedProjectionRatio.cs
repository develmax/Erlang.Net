using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedRatio(
            Term MissingLeft,
            Term MissingRight,
            Term Alternative,
            Expr.Binary Divide,
            Expr.Binary Multiply,
            Term Tag,
            Expr.Call Convert,
            Term Prefix,
            Expr.Call Render
        );

        private CheckedRatio? ReadCheckedRatio(Expr expression, string first, string second)
        {
            if (expression is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable a, Right: var absent
                        }, Body: var missing
                    },
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable b, Right: var other
                        }, Body: var skipped
                    },
                    {
                        Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                        Body: Expr.Call
                        {
                            Arguments: [
                                    var format, Expr.List
                            {
                                Tail: null, Items: [Expr.Call
                                {
                                    Arguments: [Expr.Tuple
                                    {
                                        Items: [var kind, Expr.Binary
                                        {
                                            Operator: ErlangOperators.Multiply,
                                            Left: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Divide,
                                                Left: Expr.Variable numerator, Right: Expr.Variable denominator
                                            } divide,
                                            Right: Expr.Literal multiplier
                                        } multiply]
                                    }]
                                } convert]
                            }
                                ]
                        } render
                    }
                    ]
                } || a.Name != first || b.Name != second || numerator.Name != first || denominator.Name != second
                || !TryFoldSourceConstant(absent, out var key) || !TryFoldSourceConstant(other, out var next)
                || !TryFoldSourceConstant(missing, out var fallback) || !TryFoldSourceConstant(skipped, out var repeated)
                || !fallback.Equals(repeated)
                || multiplier.Value is not FloatTerm && (multiplier.Value is not Integer factor || !factor.TryToDouble(out _))
                || !TryFoldSourceConstant(kind, out var tag) || !TryFoldSourceConstant(format, out var template)
                || !TryResolveOrdinaryCallTarget(convert, out var conversion)
                || !TryResolveOrdinaryCallTarget(render, out var renderer))
            {
                return null;
            }

            return new(
                key,
                next,
                fallback,
                divide,
                multiply,
                tag,
                convert with { Module = conversion },
                template,
                render with { Module = renderer }
            );
        }

        private void EmitCheckedRatio(
            CheckedRatio ratio,
            BeamSourceLocation at,
            int first,
            int second
        )
        {
            int skip = Label();
            int calculate = Label();
            int join = Label();
            owner.Op(ExactNotEqualTest, LabelTag, skip);
            owner.Operand(YRegisterTag, first);
            owner.LiteralOperand(ratio.MissingLeft);
            owner.Op(ExactEqualTest, LabelTag, calculate);
            owner.Operand(YRegisterTag, second);
            owner.LiteralOperand(ratio.MissingRight);
            Mark(skip);
            owner.EmitConstant(ratio.Alternative, 0);
            owner.Op(Jump, LabelTag, join);

            // A successful division is always a float. Stay in floating
            // registers through the multiplication, preserving both raises.
            Mark(calculate);
            owner.EmitArithmeticLine(ratio.Divide.SourceLine, ref at);
            EmitDivisionInput(ratio.Divide.Left, 0, () => owner.Operand(YRegisterTag, first));
            EmitDivisionInput(ratio.Divide.Right, 1, () => owner.Operand(YRegisterTag, second));
            owner.Op(FloatDivide, LabelTag, 0);
            EmitFloatRegister(0);
            EmitFloatRegister(1);
            EmitFloatRegister(0);
            owner.EmitArithmeticLine(ratio.Multiply.SourceLine, ref at);
            EmitDivisionInput(ratio.Multiply.Right, 1, () => owner.LiteralOperand(((Expr.Literal)ratio.Multiply.Right).Value));
            EmitFloatArithmeticResult(
                FloatMultiply,
                0,
                0,
                3
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(ratio.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitSlotKills([second, first]);
            at = EmitBranchCall(ratio.Convert, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(ratio.Prefix, 0);
            EmitBranchCall(ratio.Render, at);
            Mark(join);
        }

        private bool TryEmitPairedProjectionRatio(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call read },
                                Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call next },
                                Expr.Call
                        {
                            Arguments: [Expr.Call
                            {
                                Arguments: [var format, Expr.List { Tail: null, Items: [var a, var b, var branch] }]
                            } compose]
                        } finish
                            ]
                    }
                }
                ] || !DistinctBindings(
                    context,
                    left,
                    right,
                    first,
                    second
                )
                || !MatchesVariables(read.Arguments, left, context) || !MatchesVariables(next.Arguments, right, context)
                || ReadProjectionChain(a, first.Name) is not { } convertFirst
                || ReadProjectionChain(b, second.Name) is not { } convertSecond
                || ReadCheckedRatio(branch, first.Name, second.Name) is not { } ratio
                || !TryFoldSourceConstant(format, out var template)
                || !TryResolveOrdinaryCallTarget(read, out var before) || !TryResolveOrdinaryCallTarget(next, out var after)
                || !TryResolveOrdinaryCallTarget(compose, out var writer) || !TryResolveOrdinaryCallTarget(finish, out var tail))
            {
                return false;
            }

            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(2, 3);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(read with { Module = before }, location);
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(2, 1);
            owner.EmitSlotKills([2]);
            at = EmitBranchCall(next with { Module = after }, at);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(3, 0);
            at = EmitProjectionChain(convertFirst, at);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(2, 0);
            at = EmitProjectionChain(convertSecond, at);
            SaveOutgoingX(0, 0);
            EmitCheckedRatio(
                ratio,
                at,
                3,
                2
            );
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
            EmitRangeTrim(4, 0);
            owner.EmitConstant(template, 0);
            at = EmitBranchCall(compose with { Module = writer }, at);
            EmitPreparedFrameTail(new EntryCall(
                finish,
                tail,
                [],
                []
            ), at, 0);

            return true;
        }
    }
}
