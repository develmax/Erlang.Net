using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEntryDivisionConditional(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.If { Clauses: [var first, var second] }
                } clause
                ] || !HasUnconditionalParameters(clause)
                || first.Guard is not Expr.Binary comparison || GuardComparisonOpcode(comparison) == 0
                || !IsEntryOperand(comparison.Left) || !IsEntryOperand(comparison.Right)
                || second.Guard is not Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } })
            {
                return false;
            }

            Expr.Binary? firstDivision = ReadDivision(first.Body);
            Expr.Binary? secondDivision = ReadDivision(second.Body);
            if (firstDivision is null && secondDivision is null)
            {
                return false;
            }

            Term? firstValue = null;
            Term? secondValue = null;
            if (firstDivision is null && !AttributeLiteral.TryNormalizeConstant(first.Body, out firstValue)
                || secondDivision is null && !AttributeLiteral.TryNormalizeConstant(second.Body, out secondValue))
            {
                return false;
            }

            int alternative = Label();
            EmitEntryComparison(clause, comparison, alternative);
            EmitArm(firstDivision, firstValue);
            Mark(alternative);
            EmitArm(secondDivision, secondValue);

            return true;

            bool IsEntryOperand(Expr expression) => expression is Expr.Variable variable
                ? variable.Name != VariableScopeNames.Wildcard
                    && clause.Patterns.OfType<Pattern.Variable>().Any(parameter => parameter.Name == variable.Name)
                : AttributeLiteral.TryNormalizeConstant(expression, out _);

            Expr.Binary? ReadDivision(Expr expression) => expression is Expr.Binary
            { Operator: ErlangOperators.Divide } division
                && IsEntryOperand(division.Left) && IsEntryOperand(division.Right) ? division : null;

            void EmitArm(Expr.Binary? division, Term? constant)
            {
                if (division is null)
                {
                    owner.EmitConstant(constant!, 0);
                }
                else
                {
                    var previous = location;
                    owner.EmitArithmeticLine(division.SourceLine, ref previous);
                    EmitDirectFloatDivision(clause, division);
                }

                owner.instructions.WriteByte(Return);
            }
        }

        private void EmitDirectFloatDivision(Clause clause, Expr.Binary division)
        {
            EmitDirectFloatOperand(clause, division.Left, 0);
            EmitDirectFloatOperand(clause, division.Right, 1);
            EmitFloatDivisionResult(live: 0, destination: 0);
        }

        private void EmitDirectFloatOperand(Clause clause, Expr operand, int register)
        {
            owner.instructions.WriteByte(FloatConvert);
            EmitDirectOperand(clause, operand);
            EmitFloatRegister(register);
        }

        private void EmitFloatDivision(Expr.Binary division)
        {
            int operandBase = nextSlot;
            int? left = GuardSlot(division.Left, null);
            int? right = GuardSlot(division.Right, null);
            var previous = location;
            owner.EmitArithmeticLine(division.SourceLine, ref previous);

            owner.instructions.WriteByte(FloatConvert);
            GuardOperand(division.Left, left);
            EmitFloatRegister(0);
            owner.instructions.WriteByte(FloatConvert);
            GuardOperand(division.Right, right);
            EmitFloatRegister(1);
            EmitFloatDivisionResult(live: 0, destination: 0);
            ReleaseOperandSlots(operandBase);
        }
    }
}
