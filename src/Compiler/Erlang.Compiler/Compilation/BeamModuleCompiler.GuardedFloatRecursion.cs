using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNumericTuplePaths(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitMaskedTupleArguments(function, failure)
                || TryEmitAbsoluteRemainderTuple(function)
                || TryEmitScaledFloatResult(function, failure);
        }

        private bool TryEmitAbsoluteRemainderTuple(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call { Arguments: [Expr.Tuple tuple] } tail
                } clause]
                || !HasUnconditionalParameters(clause) || function.Arity == 0 || function.Arity >= FirstReservedXRegister || tuple.Items.Count != function.Arity
                || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return false;
            }

            var operations = new List<(Expr.Call Abs, Expr.Binary Rem, Integer Modulus, Expr.Binary Add, Integer Bias)>();
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                if (clause.Patterns[index] is not Pattern.Variable input || input.Name == VariableScopeNames.Wildcard
                    || tuple.Items[index] is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Remainder,
                            Left: Expr.Call
                            {
                                Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Abs,
                                DynamicRemote: false, Arguments: [Expr.Variable operand]
                            } abs,
                            Right: var divisor
                        } rem,
                        Right: Expr.Literal { Value: Integer bias }
                    } add
                    || operand.Name != input.Name || !owner.ResolvesErlangBif(abs)
                    || !AttributeLiteral.TryNormalizeConstant(divisor, out Term literal) || literal is not Integer modulus
                    || modulus.Value <= 1 || modulus.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
                {
                    return false;
                }

                operations.Add((abs, rem, modulus, add, bias));
            }

            // Each operand dies when its own abs succeeds. Never reorder failures across tuple elements.
            int live = operations.Count;
            var at = location;
            for (int index = 0; index < live; index++)
            {
                var op = operations[index];
                owner.EmitCallLine(op.Abs, at);
                at = CallLocation(op.Abs, at);
                owner.Op(GcBifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, op.Abs.Function, 1));
                owner.Operand(XRegisterTag, index);
                owner.Operand(XRegisterTag, index);

                owner.EmitArithmeticLine(op.Rem.SourceLine, ref at);
                EmitCheckedArithmetic(op.Rem.Operator, live);
                owner.EmitTypedRegister(index, NumberTypeBits, lower: 0);
                owner.LiteralOperand(op.Modulus);
                owner.Operand(XRegisterTag, index);

                owner.EmitArithmeticLine(op.Add.SourceLine, ref at);
                EmitCheckedArithmetic(op.Add.Operator, live);
                owner.EmitTypedRegister(
                    index,
                    IntegerTypeBits,
                    0,
                    (long)op.Modulus.Value - 1
                );
                owner.LiteralOperand(op.Bias);
                owner.Operand(XRegisterTag, index);
            }

            EmitOwnedRecordHeap(live + 1, live);
            owner.EmitTupleHeader(XRegisterTag, live);
            for (int index = 0; index < live; index++)
            {
                owner.Operand(XRegisterTag, index);
            }

            EmitPreparedTail(tail, at);

            return true;
        }

        private bool TryEmitMaskedTupleArguments(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable input],
                    Guard: Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module, Function: AutoImportNames.IsInteger,
                        DynamicRemote: false, Arguments: [Expr.Variable checkedInput]
                    } test,
                    Body: Expr.Sequence sequence
                },
                { Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Call unpacked }]
                || !owner.ResolvesErlangBif(test) || checkedInput.Name != input.Name
                || sequence.Items is not [.., Expr.Call packed] || !TryResolveOrdinaryCallTarget(packed, out _)
                || !TryResolveOrdinaryCallTarget(unpacked, out _) || packed.Function != unpacked.Function || packed.Module != unpacked.Module
                || tuple.Items.Count + 1 >= FirstReservedXRegister || tuple.Items.Count < 2 || tuple.Items.Count != packed.Arguments.Count || tuple.Items.Count != unpacked.Arguments.Count
                || sequence.Items.Count != tuple.Items.Count + 1 || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(tuple.Items.Cast<Pattern.Variable>().ToArray()))
            {
                return false;
            }

            int width = tuple.Items.Count;
            var names = new HashSet<string>(StringComparer.Ordinal) { input.Name };
            var columns = new List<(string Name, Expr.Binary? Shift, Expr.Binary Mask, Integer Limit)>();
            for (int index = 0; index < width; index++)
            {
                if (input.Name == VariableScopeNames.Wildcard
                    || unpacked.Arguments[index] is not Expr.Variable field || field.Name != ((Pattern.Variable)tuple.Items[index]).Name
                    || sequence.Items[index] is not Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.Binary arithmetic }
                    || bound.Name == VariableScopeNames.Wildcard || !names.Add(bound.Name)
                    || packed.Arguments[index] is not Expr.Variable result || result.Name != bound.Name)
                {
                    return false;
                }

                if (index == width - 1)
                {
                    break;
                }

                if (arithmetic is not { Operator: ErlangOperators.BitwiseAnd, Right: Expr.Literal { Value: Integer mask } }
                    || mask.Value <= 0 || mask.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
                {
                    return false;
                }

                var shift = arithmetic.Left as Expr.Binary;
                if (shift is null ? arithmetic.Left is not Expr.Variable direct || direct.Name != input.Name
                    : !ReadShift(shift, out var source, out _) || source.Name != input.Name)
                {
                    return false;
                }

                columns.Add((bound.Name, shift, arithmetic, mask));
            }

            if (sequence.Items[^2] is not Expr.Match
                {
                    Value: Expr.Binary { Operator: ErlangOperators.BitwiseOr, Left: Expr.Binary high, Right: Expr.Binary low } combine
                }
                || !ReadShift(high, out var original, out _) || original.Name != input.Name
                || !ReadShift(low, out var clipped, out int amount))
            {
                return false;
            }

            int clippedIndex = columns.FindIndex(column => column.Name == clipped.Name);
            if (clippedIndex < 0)
            {
                return false;
            }

            int fallback = Label();
            owner.Op(IsInteger, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            var at = location;
            for (int index = 0; index < columns.Count; index++)
            {
                var column = columns[index];
                int destination = index + 1;
                if (column.Shift is not null)
                {
                    EmitIntegerStep(
                        column.Shift,
                        0,
                        destination,
                        destination
                    );
                }

                int live = column.Shift is null ? destination : destination + 1;
                EmitIntegerStep(
                    column.Mask,
                    column.Shift is null ? 0 : destination,
                    destination,
                    live
                );
            }

            // The last read of the full input frees X0. The remaining projection must retain its masked input.
            EmitIntegerStep(
                high,
                0,
                0,
                width
            );
            long upper = (long)columns[clippedIndex].Limit.Value;
            EmitIntegerStep(
                low,
                clippedIndex + 1,
                width,
                width,
                upper
            );
            owner.EmitArithmeticLine(combine.SourceLine, ref at);
            EmitCheckedArithmetic(combine.Operator, width + 1);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.EmitTypedRegister(
                width,
                IntegerTypeBits,
                0,
                upper >> amount
            );
            owner.Operand(XRegisterTag, 0);
            EmitRotatedCall(packed);

            Mark(fallback);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                width,
                failure
            );
            for (int index = 0; index < width; index++)
            {
                owner.EmitTuplePart(0, index, (index + 1) % width);
            }

            at = location;
            EmitRotatedCall(unpacked);

            return true;

            static bool ReadShift(Expr.Binary operation, out Expr.Variable source, out int amount)
            {
                source = null!;
                amount = 0;
                if (operation is not
                    {
                        Operator: ErlangOperators.ShiftRight, Left: Expr.Variable operand, Right: Expr.Literal { Value: Integer shift }
                    } || shift.Value < 0 || shift.Value >= sizeof(long) * 8)
                {
                    return false;
                }

                source = operand;
                amount = (int)shift.Value;

                return true;
            }

            void EmitIntegerStep(
                Expr.Binary operation,
                int source,
                int destination,
                int live,
                long? bound = null
            )
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitCheckedArithmetic(operation.Operator, live);
                owner.EmitTypedRegister(
                    source,
                    IntegerTypeBits,
                    bound.HasValue ? 0 : null,
                    bound
                );
                owner.LiteralOperand(((Expr.Literal)operation.Right).Value);
                owner.Operand(XRegisterTag, destination);
            }

            void EmitRotatedCall(Expr.Call call)
            {
                owner.EmitOrderedTailMoves(Enumerable.Range(0, width).Select(index => (index, (index + 1) % width)).ToList(), []);
                EmitPreparedTail(call, at);
            }
        }

        private bool TryEmitScaledFloatResult(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable scale, ..],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                            Function: AutoImportNames.IsInteger, Arguments: [Expr.Variable checkedScale]
                        } test,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable lower, Right: Expr.Literal { Value: Integer minimum }
                        }
                    }
                } clause]
                || scale.Name == VariableScopeNames.Wildcard || checkedScale.Name != scale.Name || lower.Name != scale.Name
                || minimum.Value < 1 || minimum.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger || !owner.ResolvesErlangBif(test))
            {
                return false;
            }

            Expr.Call? producer = null;
            string? projected = null;
            Expr output = clause.Body;
            if (clause.Patterns is [_, Pattern.Variable state] && clause.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable number, Pattern.Variable rest] },
                        Value: Expr.Call { Arguments: [Expr.Variable initial] } call
                    },
                        Expr.Tuple { Items: [var scaled, Expr.Variable returned] }]
                }
                && DistinctBindings(
                    scale,
                    state,
                    number,
                    rest
                ) && initial.Name == state.Name && returned.Name == rest.Name)
            {
                producer = call;
                projected = number.Name;
                output = scaled;
            }
            else if (function.Arity != 1)
            {
                return false;
            }

            if (output is not Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Right: Expr.Literal { Value: Integer bias },
                    Left: Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Trunc, DynamicRemote: false,
                        Arguments: [
                            Expr.Binary { Operator: ErlangOperators.Multiply, Left: var value, Right: Expr.Variable factor } product]
                    } truncate
                } add
                || factor.Name != scale.Name || !owner.ResolvesErlangBif(truncate))
            {
                return false;
            }

            if (projected is null)
            {
                if (value is not Expr.Call { Arguments: [] } direct)
                {
                    return false;
                }

                producer = direct;
            }
            else if (value is not Expr.Variable selected || selected.Name != projected)
            {
                return false;
            }

            if (producer is not { Module: null, DynamicRemote: false } || !TryResolveOrdinaryCallTarget(producer, out _)
                || !ProvesScaledFloatInput(producer, projected is not null))
            {
                return false;
            }

            owner.Op(IsInteger, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(minimum);
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(0, 0);
            if (projected is not null)
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

            var at = EmitBranchCall(producer, location);
            int work = projected is null ? 0 : 1;
            if (projected is not null)
            {
                owner.EmitTuplePart(0, 0, work);
            }

            owner.Op(FloatMove, XRegisterTag, work);
            EmitFloatRegister(0);
            owner.EmitArithmeticLine(product.SourceLine, ref at);
            owner.instructions.WriteByte(FloatConvert);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                lower: (long)minimum.Value,
                registerTag: YRegisterTag
            );
            EmitFloatRegister(1);
            EmitFloatArithmeticResult(FloatMultiply, work, work);
            owner.EmitCallLine(truncate, at);
            at = CallLocation(truncate, at);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, work + 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, truncate.Function, 1));
            owner.EmitTypedRegister(work, FloatTypeBits);
            owner.Operand(XRegisterTag, work);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, work + 1);
            owner.EmitTypedRegister(work, IntegerTypeBits);
            owner.LiteralOperand(bias);
            owner.Operand(XRegisterTag, work);
            if (projected is not null)
            {
                // The pair itself is the only X root carried over the float allocation.
                EmitOwnedRecordHeap(3, work + 1);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, work);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitFrameReturn(1);

            return true;
        }

        private bool ProvesScaledFloatInput(Expr.Call call, bool pair)
        {
            var signature = (call.Function, call.Arguments.Count);
            if (owner.IsDeclaredNative(signature) || !localFunctions.TryGetValue(signature, out var definition)
                || definition.Clauses.Count == 0)
            {
                return false;
            }

            if (!pair && ProvesLocalFloat(call))
            {
                return true;
            }

            foreach (var clause in definition.Clauses)
            {
                var floats = new HashSet<string>(StringComparer.Ordinal);
                Expr result = clause.Body;
                if (result is Expr.Sequence sequence)
                {
                    foreach (var expression in sequence.Items.SkipLast(1))
                    {
                        if (expression is Expr.Match { Pattern: Pattern.Variable binding, Value: var source }
                            && binding.Name != VariableScopeNames.Wildcard && IsFloat(source))
                        {
                            floats.Add(binding.Name);
                        }
                    }

                    result = sequence.Items[^1];
                }

                if (pair)
                {
                    if (result is not Expr.Tuple { Items: [var field, _] })
                    {
                        return false;
                    }

                    result = field;
                }

                if (!IsFloat(result))
                {
                    return false;
                }

                bool IsFloat(Expr value) => value switch
                {
                    Expr.Variable variable => floats.Contains(variable.Name),
                    Expr.Literal { Value: FloatTerm } => true,
                    Expr.Binary { Operator: ErlangOperators.Divide } => true,
                    Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply } binary =>
                        IsFloat(binary.Left) || IsFloat(binary.Right),
                    _ => false
                };
            }

            return true;
        }

        private bool TryEmitGuardedFloatRecursion(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not
                [
                {
                    Patterns: [Pattern.Variable input],
                    Body: Expr.If { Clauses: [var shortArm, var recursiveArm] }
                } clause
                ]
                || !DistinctBindings(input)
                || ReadEntryTypeGuard(clause, clause.Guard) is not { Opcode: IsInteger, Register: 0 }
                || shortArm.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.Less,
                    Left: Expr.Variable checkedValue,
                    Right: Expr.Literal { Value: Integer threshold }
                }
                || checkedValue.Name != input.Name || threshold.Value <= 0 || threshold.Value > long.MaxValue
                || recursiveArm.Guard is not Expr.Literal { Value: Atom { Name: "true" } }
                || shortArm.Body is not Expr.Call
                {
                    Module: not null, DynamicRemote: false,
                    Arguments: [
                        Expr.Literal shortFormat,
                        Expr.List { Tail: null, Items: [Expr.Binary { Operator: ErlangOperators.Divide } fraction] }
                    ]
                } direct
                || recursiveArm.Body is not Expr.Call
                {
                    Module: not null, DynamicRemote: false,
                    Arguments: [
                        Expr.Literal recursiveFormat,
                        Expr.List
                    {
                        Tail: null,
                        Items: [
                                Expr.Binary { Operator: ErlangOperators.IntegerDivide } quotient,
                                Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Binary { Operator: ErlangOperators.Remainder } remainder]
                        } recurse
                            ]
                    }
                    ]
                } recursive
                || direct.Module != recursive.Module || direct.Function != recursive.Function
                || !TryResolveOrdinaryCallTarget(direct, out string? module) || module is null
                || IsTrappingTailBif(module, direct.Function, direct.Arguments.Count)
                || recurse.Function != function.Name || !entries.TryGetValue((recurse.Function, 1), out int entry)
                || !ReadIntegerOperand(fraction, input, out Integer scale)
                || !TryReadExactFloatDivisor(scale, out double divisor)
                || !ReadIntegerOperand(quotient, input, out Integer divisorBound) || divisorBound.Value <= 0
                || !ReadIntegerOperand(remainder, input, out Integer remainderBound) || remainderBound.Value <= 0)
            {
                return false;
            }

            const int floatListWords = 2;
            const int recursiveListWords = 4;
            const int quotientSlot = 0;
            const int recursiveFrame = 1;
            const int arity = 1;
            const int formatArity = 2;
            int repeat = Label();
            int formatter = owner.Import(module, direct.Function, formatArity);
            long lower = (long)threshold.Value;
            long upper = lower - 1;

            owner.Op(IsInteger, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, repeat);
            owner.LiteralOperand(new Integer(upper));
            owner.EmitTypedRegister(0, IntegerTypeBits);

            var previous = location;
            owner.EmitArithmeticLine(fraction.SourceLine, ref previous);
            owner.instructions.WriteByte(FloatConvert);
            owner.EmitTypedRegister(0, IntegerTypeBits, upper: upper);
            EmitFloatRegister(0);
            owner.instructions.WriteByte(FloatMove);
            owner.LiteralOperand(new FloatTerm(divisor));
            EmitFloatRegister(1);
            EmitFloatArithmeticResult(
                FloatDivide,
                live: 0,
                destination: 0,
                additionalHeapWords: floatListWords
            );
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(shortFormat.Value, 0);
            owner.EmitCallLine(direct, previous);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, formatArity);
            owner.Operand(BeamWire.UnsignedTag, formatter);

            Mark(repeat);
            EmitFrameAllocation(arity, recursiveFrame);
            EmitFrameInitialization(quotientSlot, recursiveFrame);
            previous = location;
            EmitIntegerOperation(quotient, divisorBound, YRegisterTag);
            EmitIntegerOperation(remainder, remainderBound, XRegisterTag);
            owner.EmitCallLine(recurse, previous);
            previous = CallLocation(recurse, previous);
            owner.Op(LocalCall, BeamWire.UnsignedTag, arity);
            owner.Operand(LabelTag, entry);
            owner.Op(TestHeap, BeamWire.UnsignedTag, recursiveListWords);
            owner.Operand(BeamWire.UnsignedTag, arity);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, YRegisterTag, quotientSlot);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(recursiveFormat.Value, 0);
            owner.EmitCallLine(recursive, previous);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, formatArity);
            owner.Operand(BeamWire.UnsignedTag, formatter);
            owner.Operand(BeamWire.UnsignedTag, recursiveFrame);

            return true;

            void EmitIntegerOperation(Expr.Binary operation, Integer operand, int destination)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, arity);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                owner.EmitTypedRegister(0, IntegerTypeBits, lower: lower);
                owner.LiteralOperand(operand);
                owner.Operand(destination, 0);
            }
        }

        private static bool ReadIntegerOperand(Expr.Binary operation, Pattern.Variable input, out Integer value)
        {
            if (operation is { Left: Expr.Variable source, Right: Expr.Literal { Value: Integer integer } }
                && source.Name == input.Name)
            {
                value = integer;

                return true;
            }

            value = default!;

            return false;
        }

        private static bool TryReadExactFloatDivisor(Integer scale, out double divisor)
        {
            divisor = (double)scale.Value;

            return divisor != 0 && double.IsFinite(divisor) && new BigInteger(divisor) == scale.Value;
        }
    }
}
