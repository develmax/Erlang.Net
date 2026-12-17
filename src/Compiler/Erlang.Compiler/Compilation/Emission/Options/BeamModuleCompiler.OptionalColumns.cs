using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ContextLookup(Expr.Call Call, Term Key, Term? Default);

        private ContextLookup? ReadContextLookup(Expr expression, Erlang.Pattern.Variable input)
        {
            if (expression is not Expr.Call { Arguments: [Expr.Literal key, Expr.Variable source, ..] } call
                || input.Name != source.Name || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }
            if (call.Arguments.Count == 2)
            {
                return new(call, key.Value, null);
            }

            return call.Arguments.Count == 3 && TryFoldSourceConstant(call.Arguments[2], out var value) ? new(call, key.Value, value) : null;
        }

        private BeamSourceLocation EmitContextLookup(ContextLookup lookup, BeamSourceLocation at)
        {
            if (lookup.Default is { } value)
            {
                owner.EmitConstant(value, 2);
            }
            owner.EmitConstant(lookup.Key, 0);

            return EmitBranchCall(lookup.Call, at);
        }

        private static bool IsDefaultGuard(Expr? guard) => guard is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } };

        private static Term? ReadConstantComparison(Expr? guard, string input, bool equal = true) =>
            guard is Expr.Binary { Left: Expr.Variable variable } binary && variable.Name == input
                && binary.Operator == (equal ? ErlangOperators.ExactEqual : ErlangOperators.ExactNotEqual)
                && TryFoldSourceConstant(binary.Right, out var value) ? value : null;

        private sealed record OptionalReport(ColumnListCall Call, Term Default, Term[] Keys);

        private OptionalReport? ReadOptionalReport(Expr source, Erlang.Pattern.Variable variable)
        {
            if (source is not Expr.If
                {
                    Clauses: [{ Patterns: [], Guard: { } test, Body: var first },
                    { Patterns: [], Guard: var guard, Body: var body }]
                }
                || !IsDefaultGuard(guard) || !TryFoldSourceConstant(first, out var value)
                || ReadColumnList(body, 1, 1) is not { } column || !MatchesVariables(column.Values, variable))
            {
                return null;
            }
            if (test is Expr.GuardAlternatives { Items: [var left, var right] }
                && ReadConstantComparison(left, variable.Name) is Nil && ReadConstantComparison(right, variable.Name) is { } second)
            {
                return new(column, value, [Nil.Value, second]);
            }

            return ReadConstantComparison(test, variable.Name) is { } key ? new(column, value, [key]) : null;
        }

        private void EmitOptionalReport(OptionalReport report, int slot)
        {
            int missing = report.Keys.Length == 2 ? Label() : 0;
            int convert = Label();
            int join = Label();
            if (missing != 0)
            {
                owner.Op(ExactNotEqualTest, LabelTag, missing);
                owner.Operand(YRegisterTag, slot);
                owner.LiteralOperand(report.Keys[0]);
            }
            owner.Op(ExactEqualTest, LabelTag, convert);
            if (missing == 0)
            {
                owner.Operand(YRegisterTag, slot);
            }
            else
            {
                owner.EmitTypedRegister(slot, NonNilTypeBits, registerTag: YRegisterTag);
            }
            owner.LiteralOperand(report.Keys[^1]);
            if (missing != 0)
            {
                Mark(missing);
            }
            owner.EmitConstant(report.Default, slot, YRegisterTag);
            JumpTo(join);
            Mark(convert);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, slot), null, 1);
            owner.EmitSlotKills([slot]);
            owner.EmitConstant(report.Call.Prefix[0], 0);
            EmitBranchCall(report.Call.Call, location);
            SaveOutgoingX(0, slot);
            Mark(join);
        }

        private bool TryEmitOptionalColumns(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable source], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: var first },
                        Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: var second }, Expr.Call effect,
                        Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: var renderLeft },
                        Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: var renderRight },
                        Expr.Case
                        {
                            Value: var last, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable x,
                                Erlang.Pattern.Variable y, ..]
                                } tuple], Body: var extended
                            },
                            { Guard: null, Patterns: [var otherwise], Body: var basic }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    prefix,
                    source,
                    a,
                    b,
                    left,
                    right,
                    x,
                    y
                ) || !IsWildcard(otherwise)
                || !IndependentVariables(
                    tuple.Items.Skip(2),
                    prefix,
                    source,
                    a,
                    b,
                    left,
                    right,
                    x,
                    y
                )
                || !MatchesVariables(effect.Arguments, prefix) || !TryResolveOrdinaryCallTarget(effect, out _)
                || ReadContextLookup(first, source) is not { } one || ReadContextLookup(second, source) is not { } two
                || ReadContextLookup(last, source) is not { Default: null } three
                || ReadOptionalReport(renderLeft, b) is not { } leftReport || ReadOptionalReport(renderRight, a) is not { } rightReport
                || ReadColumnList(extended, 1, 4) is not { } full || !MatchesVariables(
                    full.Values,
                    x,
                    left,
                    y,
                    right
                )
                || ReadColumnList(basic, 1, 2) is not { } shortForm || !MatchesVariables(shortForm.Values, left, right))
            {
                return false;
            }
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var at = EmitContextLookup(one, location);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            at = EmitContextLookup(two, at);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(effect, at);
            EmitOptionalReport(leftReport, 2);
            EmitOptionalReport(rightReport, 0);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            at = EmitContextLookup(three, location);
            int fallback = Label();
            owner.EmitTupleCheck(0, tuple.Items.Count, fallback);
            EmitOwnedRecordHeap(4 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 1);
            owner.EmitConstant(full.Prefix[0], 0);
            EmitRetiredBranch(full.Call, 3, at);
            Mark(fallback);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 1);
            owner.EmitConstant(shortForm.Prefix[0], 0);
            EmitRetiredBranch(shortForm.Call, 3, at);

            return true;
        }
    }
}
