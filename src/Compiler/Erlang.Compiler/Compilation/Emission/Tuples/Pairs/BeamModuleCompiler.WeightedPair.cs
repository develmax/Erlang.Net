using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairCallback(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { CaptureCount: 3, GuardFailure: null, SelfName: null }
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Arity != 5
                || function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [_, Erlang.Pattern.Variable accumulator, ..],
                    Body: Expr.Variable result
                } fallback]
                || !HasUnconditionalParameters(fallback) || IsWildcard(accumulator) || result.Name != accumulator.Name)
                return false;

            return TryEmitWeightedPair(function) || TryEmitMirroredPairs(function);
        }

        // Both unit components must be materialized before the following
        // allocating generic operation. The radius is still available in x0.
        private void EmitSpilledNorm(bool reversed)
        {
            owner.instructions.WriteByte(TestHeap);
            EmitFloatHeap(1, 0, 2);
            SaveRealOperand(reversed ? 1 : 0, XRegisterTag, 1);
            SaveRealOperand(reversed ? 0 : 1, XRegisterTag, 2);
        }

        private void ConvertRealResult()
        {
            owner.instructions.WriteByte(FloatConvert);
            owner.EmitTypedRegister(3, NumberTypeBits);
            EmitFloatRegister(0);
        }

        private void EmitSummedPair(
            SummedPair result,
            int slots,
            bool pair,
            bool reversed,
            BeamSourceLocation at
        )
        {
            for (int i = 0; i < 2; i++)
            {
                ReadRealOperand(XRegisterTag, reversed ? 2 - i : i + 1, i + 1);
                EmitRealBinary(
                    result.Products[i],
                    i + 1,
                    0,
                    1 - i,
                    ref at
                );
                if (pair)
                {
                    owner.EmitTuplePart(
                        slots - 1,
                        i,
                        0,
                        YRegisterTag
                    );
                    ReadRealOperand(
                        XRegisterTag,
                        0,
                        2,
                        convert: true
                    );
                }
                else
                    ReadRealOperand(
                        YRegisterTag,
                        i + 1,
                        2,
                        convert: true
                    );

                EmitRealBinary(
                    result.Sums[i],
                    2,
                    1 - i,
                    1 - i,
                    ref at
                );
            }

            owner.instructions.WriteByte(TestHeap);
            EmitFloatHeap(0, 3, 2);
            SaveRealOperand(pair ? 0 : 1, XRegisterTag, 0);
            SaveRealOperand(pair ? 1 : 0, XRegisterTag, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, pair ? 1 : 0), (XRegisterTag, pair ? 0 : 1));
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitWeightedPair(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, var skip] },
                        Erlang.Pattern.Variable original, Erlang.Pattern.Variable compared, ..],
                    Guard: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable a, Right: Expr.Variable b },
                    Body: Expr.Variable keep
                } same,
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [var ignored, var pattern] },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] },
                        Erlang.Pattern.Variable capturedKey, Erlang.Pattern.Variable charge, Erlang.Pattern.Variable origin],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Value: Expr.Case { Value: Expr.Tuple { Items: [_, Expr.Variable p] } } } normalize,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable factor, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Divide, Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply, Left: Expr.Literal { Value: FloatTerm constant },
                                    Right: Expr.Binary { Operator: ErlangOperators.Multiply, Left: Expr.Variable q, Right: Expr.Variable source } weight
                                } numerator,
                                Right: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Binary square, Right: Expr.Literal { Value: FloatTerm bias } } denominator
                            } ratio
                        },
                        var body]
                    }
                }, _]
                || !IsWildcard(skip) || IsWildcard(key) || IsWildcard(original) || IsWildcard(compared)
                || !IndependentVariables(same.Patterns.Skip(1), key) || key.Name != a.Name || compared.Name != b.Name
                || original.Name != keep.Name || !IsWildcard(ignored)
                || ReadEventRecord(pattern) is not { Alias: null, Fields.Count: 2 } record
                || !record.Fields.TryGetValue(p.Name, out int position) || !record.Fields.TryGetValue(q.Name, out int amount)
                || position >= amount || source.Name != charge.Name
                || ReadPairNorm(normalize, origin, new Erlang.Pattern.Variable(p.Name)) is not { } norm
                || !DistinctBindings(
                    x,
                    y,
                    capturedKey,
                    charge,
                    origin,
                    factor,
                    norm.X,
                    norm.Y,
                    norm.Magnitude,
                    new Erlang.Pattern.Variable(p.Name),
                    new Erlang.Pattern.Variable(q.Name)
                )
                || !ReadsPairOperation(
                    square,
                    ErlangOperators.Multiply,
                    norm.Magnitude,
                    norm.Magnitude
                )
                || ReadSummedPair(
                    body,
                    norm,
                    x,
                    y,
                    factor
                ) is not { } vector)
                return false;

            int next = Label();
            int failed = Label();
            int other = Label();
            EmitTupleArityGuard(0, 2, other);
            owner.EmitTuplePart(0, 0, 5);
            owner.Op(NumericEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 5);
            owner.Operand(XRegisterTag, 2);
            ReturnInput();
            Mark(next);
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                other
            );
            // The coefficient is still live when the pair guard succeeds.
            owner.frameEntryTupleReads.Add((next, 0, amount, 2));
            owner.EmitTuplePart(0, amount, 2);
            EmitTupleArityGuard(1, 2, other);
            owner.EmitTuplePart(0, position, 0);
            var at = EmitPairNorm(
                norm,
                XRegisterTag,
                4,
                0,
                5,
                failed,
                4,
                [2, 3, 1],
                1,
                false
            );
            EmitSpilledNorm(false);
            owner.EmitArithmeticLine(weight.SourceLine, ref at);
            EmitCheckedArithmetic(weight.Operator, 3);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 3);
            ConvertRealResult();
            ReadRealLiteral(constant, 1);
            EmitRealBinary(
                numerator,
                0,
                1,
                0,
                ref at
            );
            ReadRealOperand(XRegisterTag, 0, 1);
            EmitRealBinary(
                square,
                1,
                1,
                1,
                ref at
            );
            ReadRealLiteral(bias, 2);
            EmitRealBinary(
                denominator,
                1,
                2,
                1,
                ref at
            );
            EmitRealBinary(
                ratio,
                0,
                1,
                0,
                ref at
            );
            EmitSummedPair(
                vector,
                5,
                true,
                false,
                at
            );

            Mark(failed);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            EmitPreparedTail(norm.Failure, location);
            Mark(other);
            ReturnInput();

            return true;

            void ReturnInput()
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }
        }
    }
}
