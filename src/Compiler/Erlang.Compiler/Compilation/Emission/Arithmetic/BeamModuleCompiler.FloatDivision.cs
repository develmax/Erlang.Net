using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ResidueStep(
            int Field,
            Expr.Binary Product,
            Integer Factor,
            Expr.Binary Remainder,
            Integer Modulus
        );

        private sealed record ResidueState(
            Expr.Match Match,
            Term ReadKey,
            Term Alternative,
            Expr.Call Initialize,
            Expr.Call Store,
            Term WriteKey
        );

        private sealed record ResidueFraction(
            int Index,
            Expr.Binary Divide,
            Term Divisor,
            Expr.Binary? Combine
        );

        private ResidueState? ReadResidueState(IReadOnlyList<Expr> expressions)
        {
            if (expressions[0] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple,
                    Value: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Get,
                            DynamicRemote: false, Arguments: [Expr.Literal read]
                        } get,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal alternative],
                            Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [] } initialize
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable current], Body: Expr.Variable returned
                        }]
                    }
                } match
                || !owner.ResolvesErlangBif(get) || !entries.ContainsKey((initialize.Function, 0))
                || !DistinctBindings(current) || current.Name != returned.Name
                || expressions[^3] is not Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Put,
                    DynamicRemote: false, Arguments: [Expr.Literal write, Expr.Tuple]
                } store || !owner.ResolvesErlangBif(store))
            {
                return null;
            }

            return new(
                match,
                read.Value,
                alternative.Value,
                initialize,
                store,
                write.Value
            );
        }

        private bool TryEmitResidueFractions(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence { Items: var expressions } } clause]
                || expressions.Count < 4
                || expressions[^2] is not Expr.Match { Pattern: Pattern.Variable total, Value: var sum })
            {
                return false;
            }

            ResidueState? state = null;
            Pattern.Tuple input;
            Expr.Tuple output;
            Expr final;
            if (clause.Patterns is [Pattern.Tuple fields] && expressions[^1] is Expr.Tuple { Items: [var term, Expr.Tuple tuple] })
            {
                input = fields;
                output = tuple;
                final = term;
            }
            else if (clause.Patterns.Count == 0 && ReadResidueState(expressions) is { } dictionary)
            {
                state = dictionary;
                input = (Pattern.Tuple)dictionary.Match.Pattern;
                output = (Expr.Tuple)dictionary.Store.Arguments[1];
                final = expressions[^1];
            }
            else
            {
                return false;
            }

            int count = input.Items.Count;
            int first = state is null ? 0 : 1;
            if (count < 2 || count + 2 >= FirstReservedXRegister || output.Items.Count != count
                || expressions.Count != count + (state is null ? 2 : 4)
                || final is not Expr.Binary
                {
                    Operator: ErlangOperators.Minus, Left: Expr.Variable original,
                    Right: Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                        Arguments: [Expr.Variable argument]
                    } round
                } subtract
                || original.Name != total.Name || argument.Name != total.Name || !IsRoundingCall(round))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { VariableScopeNames.Wildcard };
            if (!names.Add(total.Name))
            {
                return false;
            }

            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                if (input.Items[i] is not Pattern.Variable field || !names.Add(field.Name))
                {
                    return false;
                }

                positions.Add(field.Name, i);
            }

            var steps = new List<ResidueStep>();
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                if (expressions[first + i] is not Expr.Match
                    {
                        Pattern: Pattern.Variable result,
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Remainder,
                            Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Multiply, Left: Expr.Variable source, Right: var multiplier
                            } product,
                            Right: var divisor
                        } remainder
                    }
                    || !names.Add(result.Name) || !positions.Remove(source.Name, out int index)
                    || !TryFoldSourceConstant(multiplier, out var constant) || constant is not Integer factor
                    || !TryFoldSourceConstant(divisor, out var modulus) || modulus is not Integer positive
                    || positive.Value <= 1 || positive.Value - 1 > BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
                {
                    return false;
                }

                indices.Add(result.Name, i);
                steps.Add(new(
                    index,
                    product,
                    factor,
                    remainder,
                    positive
                ));
            }

            var tupleOrder = new List<int>();
            foreach (var element in output.Items)
            {
                if (element is not Expr.Variable item || !indices.TryGetValue(item.Name, out int index))
                {
                    return false;
                }

                tupleOrder.Add(index);
            }

            // Every step stays live through the state construction and the
            // floating reduction. Reject holes, repeated inputs and other uses.
            if (tupleOrder.Distinct().Count() != count
                || ReadResidueFractions(sum, indices) is not { } fractions)
            {
                return false;
            }

            if (state is not null)
            {
                EmitResidueStateRead(state, count);
                failure = Label();
            }

            EmitTupleShapeTest(
                XRegisterTag,
                0,
                count,
                failure
            );
            int tag = state is null ? XRegisterTag : YRegisterTag;
            var registers = new int[count];
            var at = location;
            for (int i = 0; i < count; i++)
            {
                // Project just before the first use. The tuple dies at the
                // final projection. A saved result frees its X immediately.
                int scratch = i == count - 1 ? 0 : state is null ? i + 1 : 1;
                int live = state is null ? Math.Min(count, i + 2) : scratch + 1;
                int target = state is null ? scratch : count - 1 - i;
                registers[i] = target;
                var step = steps[i];
                owner.EmitTuplePart(0, step.Field, scratch);
                owner.EmitArithmeticLine(step.Product.SourceLine, ref at);
                EmitCheckedArithmetic(step.Product.Operator, live);
                owner.Operand(XRegisterTag, scratch);
                owner.LiteralOperand(step.Factor);
                owner.Operand(XRegisterTag, scratch);
                owner.EmitArithmeticLine(step.Remainder.SourceLine, ref at);
                EmitCheckedArithmetic(step.Remainder.Operator, live);
                owner.EmitTypedRegister(scratch, NumberTypeBits);
                owner.LiteralOperand(step.Modulus);
                owner.Operand(tag, target);
            }

            if (state is not null)
            {
                EmitOwnedRecordHeap(count + 1, 0);
                EmitStateTuple(1);
                owner.EmitConstant(state.WriteKey, 0);
                at = EmitBranchCall(state.Store, at);
            }

            int retained = state is null ? count : 0;
            foreach (var fraction in fractions)
            {
                var divide = fraction.Divide;
                int inputRegister = registers[fraction.Index];
                long bound = (long)(steps[fraction.Index].Modulus.Value - 1);
                int left = fraction.Combine is null ? 0 : 1;
                owner.EmitArithmeticLine(divide.SourceLine, ref at);
                EmitDivisionInput(divide.Left, left, () => owner.EmitTypedRegister(
                    inputRegister,
                    IntegerTypeBits,
                    -bound,
                    bound,
                    tag
                ));
                EmitDivisionInput(divide.Right, left + 1, () => owner.LiteralOperand(fraction.Divisor));
                owner.Op(FloatDivide, LabelTag, 0);
                EmitFloatRegister(left);
                EmitFloatRegister(left + 1);
                EmitFloatRegister(left);
                if (fraction.Combine is { } combine)
                {
                    owner.EmitArithmeticLine(combine.SourceLine, ref at);
                    byte opcode = combine.Operator switch
                    {
                        ErlangOperators.Plus => FloatAdd,
                        ErlangOperators.Minus => FloatSubtract,
                        _ => FloatMultiply
                    };
                    owner.Op(opcode, LabelTag, 0);
                    EmitFloatRegister(0);
                    EmitFloatRegister(left);
                    EmitFloatRegister(0);
                }
            }

            // The ordinary BIF needs a boxed value. Keep the original float
            // through rounding and reserve the final tuple words with fsub.
            owner.instructions.WriteByte(TestHeap);
            EmitFloatHeap(retained, 0);
            owner.instructions.WriteByte(FloatMove);
            EmitFloatRegister(0);
            owner.Operand(XRegisterTag, retained);
            owner.EmitCallLine(round, at);
            EmitSizeInstruction(round.Function, 0, retained + 1);
            owner.EmitTypedRegister(retained, FloatTypeBits);
            owner.Operand(XRegisterTag, retained + 1);
            owner.Op(FloatMove, XRegisterTag, retained);
            EmitFloatRegister(0);
            at = CallLocation(round, at);
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitDivisionInput(round, 1, () => owner.EmitTypedRegister(retained + 1, IntegerTypeBits));
            EmitFloatArithmeticResult(
                FloatSubtract,
                retained,
                retained,
                state is null ? count + 1 + 3 : 0
            );
            if (state is null)
            {
                EmitStateTuple(0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, retained);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitFrameReturn(count);
                Mark(failure);
                var match = state.Match;
                owner.EmitLine(match.SourceLine == 0 ? location : new(match.PreprocessorFile ?? location.File, match.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;

            void EmitStateTuple(int destination)
            {
                owner.EmitTupleHeader(XRegisterTag, count, destination);
                foreach (int index in tupleOrder)
                {
                    owner.Operand(tag, registers[index]);
                }
            }
        }

        private static List<ResidueFraction>? ReadResidueFractions(Expr sum, Dictionary<string, int> indices)
        {
            // Consume the left spine only. Reassociation would change IEEE
            // rounding, and a differently nested right side needs more FRs.
            var fractions = new List<ResidueFraction>();
            while (sum is Expr.Binary
                {
                    Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply
                } binary)
            {
                if (!Collect(binary.Right, binary))
                {
                    return null;
                }

                sum = binary.Left;
            }

            if (!Collect(sum, null) || indices.Count != 0)
            {
                return null;
            }

            fractions.Reverse();

            return fractions;

            bool Collect(Expr expression, Expr.Binary? combine)
            {
                if (expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.Divide, Left: Expr.Variable name, Right: var denominator
                    } divide || !indices.Remove(name.Name, out int index)
                    || !TryFoldSourceConstant(denominator, out var literal) || literal is not (Integer or FloatTerm))
                {
                    return false;
                }

                fractions.Add(new(
                    index,
                    divide,
                    literal,
                    combine
                ));

                return true;
            }
        }

        private void EmitResidueStateRead(ResidueState state, int slots)
        {
            int found = Label();
            int ready = Label();
            int saved = slots - 1;
            EmitFrameAllocation(0, slots);
            EmitFrameInitialization(0, saved);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(state.ReadKey);
            owner.Operand(YRegisterTag, saved);
            owner.Op(ExactEqualTest, LabelTag, found);
            owner.Operand(YRegisterTag, saved);
            owner.LiteralOperand(state.Alternative);
            EmitFrameInitialization(saved, slots);
            EmitBranchCall(state.Initialize, location);
            JumpTo(ready);
            Mark(found);
            ReloadOutgoingY(saved, 0);
            Mark(ready);
        }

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
