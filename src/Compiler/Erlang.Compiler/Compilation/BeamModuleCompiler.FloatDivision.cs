using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitKnownFloatConversionAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Binary append }]
                || input.Name == VariableScopeNames.Wildcard || append.Operator != ErlangOperators.Append
                || append.Left is not Expr.Call conversion || conversion.Function != AutoImportNames.FloatToList
                || !owner.ResolvesErlangBif(conversion) || conversion.Arguments.Count is < 1 or > 2
                || conversion.Arguments[0] is not Expr.Binary
                {
                    Operator: ErlangOperators.Multiply,
                    Left: Expr.Variable value,
                    Right: Expr.Literal { Value: Integer scale }
                } multiply || value.Name != input.Name
                || !AttributeLiteral.TryNormalizeConstant(append.Right, out Term suffix) || suffix is not Cons
                || conversion.Arguments.Count == 2 && !AttributeLiteral.TryNormalizeConstant(conversion.Arguments[1], out _))
            {
                return false;
            }

            double numericScale = (double)scale.Value;
            if (!double.IsFinite(numericScale) || new System.Numerics.BigInteger(numericScale) != scale.Value
                || !HasProvenFloatArgument(function, 0))
            {
                return false;
            }

            owner.Op(FloatMove, XRegisterTag, 0);
            EmitFloatRegister(0);
            owner.instructions.WriteByte(FloatMove);
            owner.LiteralOperand(new FloatTerm(numericScale));
            EmitFloatRegister(1);
            var previous = location;
            owner.EmitArithmeticLine(multiply.SourceLine, ref previous);
            owner.Op(FloatMultiply, LabelTag, 0);
            EmitFloatRegister(0);
            EmitFloatRegister(1);
            EmitFloatRegister(0);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            EmitFloatHeap(live: 0, additionalHeapWords: 0);
            owner.instructions.WriteByte(FloatMove);
            EmitFloatRegister(0);
            owner.Operand(XRegisterTag, 0);
            if (conversion.Arguments.Count == 2)
            {
                owner.EmitConstant(conversion.Arguments[1], 1);
            }

            owner.EmitCallLine(conversion, previous);
            Call(ErlangModuleNames.Module, conversion.Function, conversion.Arguments.Count);
            owner.EmitConstant(suffix, 1);
            previous = CallLocation(conversion, previous);
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
            owner.Operand(BeamWire.UnsignedTag, 0);

            return true;
        }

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
