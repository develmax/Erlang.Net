using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_opt:float_load_reg/3. Conversion of a literal must not
        // move an exception from runtime to compilation. Integer.TryToDouble
        // implements round-to-nearest-even and rejects non-finite results.
        private void EmitDivisionInput(Expr expression, int register, Action emitSource)
        {
            FloatTerm? value = null;
            if (AttributeLiteral.TryNormalizeConstant(expression, out var constant))
            {
                value = constant switch
                {
                    FloatTerm floating => floating,
                    Integer integer when integer.TryToDouble(out double converted) => new FloatTerm(converted),
                    _ => null
                };
            }

            if (value is null)
            {
                owner.instructions.WriteByte(FloatConvert);
                emitSource();
            }
            else
            {
                owner.instructions.WriteByte(FloatMove);
                owner.LiteralOperand(value);
            }

            EmitFloatRegister(register);
        }

        private bool TryEmitRoundedMapResult(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Arity >= FirstReservedXRegister || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable size,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Module: null or ErlangModuleNames.Module,
                                Arguments: [
                                Expr.Call
                                {
                                    DynamicRemote: false, Module: MathNativeNames.Module,
                                    Arguments: [
                                    Expr.Binary
                                    {
                                        Operator: ErlangOperators.Divide,
                                        Left: Expr.Variable numerator,
                                        Right: var divisor
                                    } divide]
                                } math]
                            } convert
                        },
                        Expr.Match { Pattern: Pattern.Variable computed, Value: Expr.Call producer },
                        Expr.Map { Fields.Count: > 0 } map]
                    }
                } clause]
                || !IsRoundingCall(convert) || !ReturnsMathFloat(math.Function, math.Arguments.Count)
                || !TryFoldSourceConstant(divisor, out var denominator) || denominator is not (Integer or FloatTerm)
                || !DistinctBindings(size, computed)
                || producer.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(producer, out var module) || module is null or ErlangModuleNames.Module
                || map.Fields.Any(field => field.Exact != map.Fields[0].Exact)
                || ReadDirectMapFields(map) is not { } fields || fields.Count != map.Fields.Count)
            {
                return false;
            }

            var projection = ReadEntryMapProjection(clause);
            if (projection is null && !HasUnconditionalParameters(clause))
            {
                return false;
            }

            string[] parameters = projection?.Parameters
                ?? clause.Patterns.Cast<Pattern.Variable>().Select(variable => variable.Name).ToArray();
            int input = Array.IndexOf(parameters, numerator.Name);
            if (input < 0 || numerator.Name == VariableScopeNames.Wildcard
                || parameters.Contains(size.Name) || parameters.Contains(computed.Name))
            {
                return false;
            }

            bool exact = map.Fields[0].Exact;
            string? basis = (map.Base as Expr.Variable)?.Name;
            if (map.Base is not null && (basis is null || projection is null
                    || basis != parameters[projection.Input] || basis == VariableScopeNames.Wildcard)
                || exact && (basis is null || map.FailureSourceLine <= 0))
            {
                return false;
            }

            int destination = -1;
            var constants = new List<(int Destination, Term Value)>();
            for (int i = 0; i < producer.Arguments.Count; i++)
            {
                var argument = producer.Arguments[i];
                if (argument is Expr.Variable parameter && parameter.Name == size.Name && destination < 0)
                {
                    destination = i;
                }
                else if (TryFoldSourceConstant(argument, out var literal))
                {
                    constants.Add((i, literal));
                }
                else
                {
                    return false;
                }
            }

            // Save only map operands that span the calls. The numerator may
            // die at fconv, so it does not by itself extend the live X prefix.
            var survivors = new HashSet<string>(StringComparer.Ordinal);
            foreach (var value in fields.Values)
            {
                if (value is not Expr.Variable field || field.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                survivors.Add(field.Name);
            }

            if (destination < 0 || !survivors.Remove(computed.Name))
            {
                return false;
            }

            if (basis is not null)
            {
                survivors.Add(basis);
            }

            int live = 0;
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = parameters.Length - 1; i >= 0; i--)
            {
                if (survivors.Contains(parameters[i]))
                {
                    saved.Add(parameters[i], saved.Count);
                    live = Math.Max(live, i + 1);
                }
            }

            if (saved.Count != survivors.Count)
            {
                return false;
            }

            if (projection is not null)
            {
                EmitEntryMapProjection(projection, function.Arity, failure);
            }

            var at = location;
            owner.EmitArithmeticLine(divide.SourceLine, ref at);
            EmitDivisionInput(divide.Left, 0, () => owner.Operand(XRegisterTag, input));
            EmitDivisionInput(divisor, 1, () => owner.LiteralOperand(denominator));
            owner.Op(FloatDivide, LabelTag, 0);
            EmitFloatRegister(0);
            EmitFloatRegister(1);
            EmitFloatRegister(0);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, saved.Count);
            EmitFloatHeap(live, additionalHeapWords: 0);
            for (int i = parameters.Length - 1; i >= 0; i--)
            {
                if (saved.TryGetValue(parameters[i], out int slot))
                {
                    SaveOutgoingX(i, slot);
                }
            }

            owner.instructions.WriteByte(FloatMove);
            EmitFloatRegister(0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(math, at);
            owner.EmitCallLine(convert, at);
            EmitSizeInstruction(convert.Function, failure: 0, live: 1);
            owner.EmitTypedRegister(0, FloatTypeBits);
            owner.Operand(XRegisterTag, destination);
            owner.EmitOrderedTailMoves([], constants);
            at = EmitBranchCall(producer, CallLocation(convert, at));

            // A matched map guarantees the base type, not existence of every
            // exact key. Keep the map update's own failure location and X0.
            if (exact)
            {
                var update = new BeamSourceLocation(map.FailureSourceFile ?? location.File, map.FailureSourceLine);
                if (update != at)
                {
                    owner.EmitLine(update);
                }
            }

            EmitMapInstruction(
                exact,
                0,
                basis is null ? null : saved[basis],
                1,
                fields.Count,
                sourceTag: YRegisterTag
            );
            foreach (var (key, expression) in fields)
            {
                owner.LiteralOperand(key);
                string name = ((Expr.Variable)expression).Name;
                if (name == computed.Name)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, saved[name]);
                }
            }

            owner.EmitFrameReturn(saved.Count);

            return true;
        }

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
            EmitDivisionInput(operand, register, () => EmitDirectOperand(clause, operand));
        }

        private void EmitFloatDivision(Expr.Binary division)
        {
            int operandBase = nextSlot;
            int? left = GuardSlot(division.Left, null);
            int? right = GuardSlot(division.Right, null);
            var previous = location;
            owner.EmitArithmeticLine(division.SourceLine, ref previous);

            EmitDivisionInput(division.Left, 0, () => GuardOperand(division.Left, left));
            EmitDivisionInput(division.Right, 1, () => GuardOperand(division.Right, right));
            EmitFloatDivisionResult(live: 0, destination: 0);
            ReleaseOperandSlots(operandBase);
        }
    }
}
