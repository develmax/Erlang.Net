using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedArithmeticColumn(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: var guard, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Call
                        {
                            Arguments: [Expr.Binary
                            {
                                Operator: ErlangOperators.Multiply or ErlangOperators.Plus or ErlangOperators.Minus,
                                Left: Expr.Variable source, Right: Expr.Literal { Value: Integer factor }
                            } operation, ..]
                        } inner]
                    } outer
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var otherwise }]
                || IsWildcard(input) || input.Name != source.Name || !ReadIntegerFloor(guard, input, out var bound)
                || TermOrderLowerBound(bound) is not long minimum || !TryFoldSourceConstant(otherwise, out var fallback)
                || !TryResolveOrdinaryCallTarget(inner, out _) || !TryResolveOrdinaryCallTarget(outer, out _))
            {
                return false;
            }
            var trailing = new List<Term>();
            foreach (var argument in inner.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(argument, out var constant))
                {
                    return false;
                }
                trailing.Add(constant);
            }
            int done = Label();
            owner.Op(IsInteger, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, done);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(bound);
            var at = location;
            owner.EmitArithmeticLine(operation.SourceLine, ref at);
            EmitCheckedArithmetic(operation.Operator, 1);
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: minimum);
            owner.LiteralOperand(factor);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 0);
            for (int i = trailing.Count - 1; i >= 0; --i)
            {
                owner.EmitConstant(trailing[i], i + 1);
            }
            at = EmitBranchCall(inner, at);
            EmitRetiredBranch(outer, 0, at);
            Mark(done);
            owner.EmitLiteralReturn(fallback);

            return true;
        }

        private sealed record QuotientColumn(
            Expr.Binary Divide,
            Integer Threshold,
            Term Default,
            ColumnListCall Format
        );

        private QuotientColumn? ReadQuotientColumn(Expr.If branch, Erlang.Pattern.Variable input, Expr report)
        {
            if (branch.Clauses is not [
                {
                    Patterns: [], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable source,
                        Right: Expr.Literal { Value: Integer floor }
                    }
                },
                { Patterns: [], Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var fallback }]
                || input.Name != source.Name || TermOrderLowerBound(floor) is null || !TryFoldSourceConstant(fallback, out var empty)
                || ReadColumnList(report, 1, 1) is not
                {
                    Values: [Expr.Binary
                    {
                        Operator: ErlangOperators.Divide,
                        Left: Expr.Variable value, Right: Expr.Literal { Value: Integer divisor }
                    } division]
                } output
                || value.Name != input.Name || !TryReadExactFloatDivisor(divisor, out _))
            {
                return null;
            }

            return new(
                division,
                floor,
                empty,
                output
            );
        }

        private void EmitQuotientColumn(QuotientColumn plan, int tag, ref BeamSourceLocation at)
        {
            owner.EmitArithmeticLine(plan.Divide.SourceLine, ref at);
            EmitDivisionInput(
                plan.Divide.Left,
                0,
                () => owner.EmitTypedRegister(
                    0,
                    AnyTypeBits,
                    lower: TermOrderLowerBound(plan.Threshold),
                    registerTag: tag
                )
            );
            EmitDivisionInput(plan.Divide.Right, 1, () => owner.LiteralOperand(((Expr.Literal)plan.Divide.Right).Value));
            EmitFloatArithmeticResult(
                FloatDivide,
                0,
                0,
                ConsHeapWords
            );
            EmitSingleColumn(plan.Format);
        }

        private void EmitSingleColumn(ColumnListCall column)
        {
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitConstant(column.Prefix[0], 0);
        }

        private bool TryEmitConditionalQuotient(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [{ Guard: null } row])
            {
                return false;
            }
            if (row is
                {
                    Patterns: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable input],
                    Body: Expr.If { Clauses: [{ Body: Expr.Sequence { Items: [Expr.Call effect, var emit] } }, _] } branch
                }
                && DistinctBindings(prefix, input) && MatchesVariables(effect.Arguments, prefix) && TryResolveOrdinaryCallTarget(effect, out _)
                && ReadQuotientColumn(branch, input, emit) is { } plan)
            {
                int done = Label();
                owner.Op(IsLess, LabelTag, done);
                owner.LiteralOperand(plan.Threshold);
                owner.Operand(XRegisterTag, 1);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                var at = EmitBranchCall(effect, location);
                EmitQuotientColumn(plan, YRegisterTag, ref at);
                EmitRetiredBranch(plan.Format.Call, 1, at);
                Mark(done);
                owner.EmitLiteralReturn(plan.Default);

                return true;
            }
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable source], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Literal key, Expr.Variable from, var seed]
                            } select
                        },
                    Expr.Match { Pattern: Erlang.Pattern.Variable text, Value: Expr.If { Clauses: [{ Body: var format }, _] } choice }, var finish]
                    }
                }
                || !DistinctBindings(source, bound, text) || from.Name != source.Name || !TryFoldSourceConstant(seed, out var initial)
                || !TryResolveOrdinaryCallTarget(select, out _) || ReadQuotientColumn(choice, bound, format) is not { } item
                || ReadColumnList(finish, 1, 1) is not { } result || !MatchesVariables(result.Values, text))
            {
                return false;
            }
            int fallback = Label();
            int join = Label();
            EmitFrameAllocation(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(initial, 2);
            owner.EmitConstant(key.Value, 0);
            var previous = EmitBranchCall(select, location);
            owner.Op(IsLess, LabelTag, fallback);
            owner.LiteralOperand(item.Threshold);
            owner.Operand(XRegisterTag, 0);
            EmitQuotientColumn(item, XRegisterTag, ref previous);
            previous = EmitBranchCall(item.Format.Call, previous);
            JumpTo(join);
            Mark(fallback);
            owner.EmitConstant(item.Default, 0);
            Mark(join);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitSingleColumn(result);
            EmitRetiredBranch(result.Call, 0, previous);

            return true;
        }
    }
}
