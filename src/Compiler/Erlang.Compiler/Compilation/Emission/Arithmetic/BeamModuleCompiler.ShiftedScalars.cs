using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Propagate a fixed-width extraction through a shift and a
        // boolean selector. Only integer operands admit the exact test.
        private Action? PlanShiftedProjection(Clause row, Erlang.Pattern.Variable field, int width)
        {
            if (row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call
                        {
                            Arguments: [Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.Literal { Value: Integer expected },
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.ShiftRight, Left: Expr.Variable source,
                                    Right: Expr.Literal { Value: Integer shift }
                                } shifted
                            }]
                        } select
                    },
                    Expr.Call
                    {
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Plus,
                            Left: Expr.Variable original, Right: Expr.Variable offset
                        } sum]
                    } transform]
                }
                || !DistinctBindings(field, saved) || source.Name != field.Name || original.Name != field.Name
                || offset.Name != saved.Name || shift.Value < 0 || shift.Value >= width
                || IntegerSelectorBounds(select) is not { } bounds || !BindColumnCall(ref transform))
            {
                return null;
            }

            long maximum = (1L << width) - 1;
            long upper = maximum >> (int)shift.Value;
            if (expected.Value < 0 || expected.Value > upper)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(5, 1);
                SaveOutgoingX(4, 0);
                var at = location;
                owner.EmitArithmeticLine(shifted.SourceLine, ref at);
                EmitCheckedArithmetic(shifted.Operator, 5);
                owner.EmitTypedRegister(
                    4,
                    IntegerTypeBits,
                    0,
                    maximum
                );
                owner.LiteralOperand(shift);
                owner.Operand(XRegisterTag, 0);
                EmitTotalBinaryBif(ErlangOperators.ExactEqual,
                    () => owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        0,
                        upper
                    ),
                    () => owner.LiteralOperand(expected));
                at = EmitBranchCall(select, at);
                owner.EmitArithmeticLine(sum.SourceLine, ref at);
                EmitCheckedArithmetic(sum.Operator, 1);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    maximum,
                    YRegisterTag
                );
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    bounds.Min,
                    bounds.Max
                );
                owner.Operand(XRegisterTag, 0);
                EmitBranchTail(transform, 1, at);
            };
        }

        private (long Min, long Max)? IntegerSelectorBounds(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call)
                || localFunctions[(call.Function, 1)].Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                    Body: var yes
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                    Body: var no
                }]
                || !TryFoldSourceConstant(yes, out var left) || !TryFoldSourceConstant(no, out var right)
                || left is not Integer a || right is not Integer b
                || !Fits(a) || !Fits(b))
            {
                return null;
            }

            return (Math.Min((long)a.Value, (long)b.Value), Math.Max((long)a.Value, (long)b.Value));

            static bool Fits(Integer value) => value.Value >= BeamBinaryExtractRangeLimits.MinimumEncodedInteger
                && value.Value <= BeamBinaryExtractRangeLimits.MaximumEncodedInteger;
        }

        // An unused leaf is still a binding. Repeated names require
        // equality checks and must keep the ordinary pattern matcher.
        private Func<int, Action>? PlanCheckedProductField(Clause row, Atom write, int failure)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Literal mode, AliasPattern alias, _],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: var low, Right: Expr.Variable x },
                        Right: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable y, Right: var high }
                    },
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable first,
                            Value: Expr.Call { Arguments: [Expr.Variable input] } convert
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable second, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable start, Right: Expr.Call
                                {
                                    Arguments: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Less,
                                        Left: Expr.Variable source, Right: Expr.Literal { Value: Integer limit }
                                    }]
                                } select
                            } difference
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Integer check },
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.ShiftRight,
                                Left: Expr.Variable test, Right: Expr.Literal { Value: Integer shift }
                            } shifted
                        },
                    Expr.Bits
                        {
                            Segments: [
                            {
                                Type: BitSegmentTypes.Integer, Endian: BitByteOrders.Big,
                                Unit: BitSyntaxDefaults.NumericUnit, Value: Expr.Variable value, Size: Expr.Literal { Value: Integer size }
                            } field]
                        } bits
                ]
                    }
                }
                || !mode.Value.Equals(write) || !TryReadPatternAlias(alias, out var data, out var pattern)
                || pattern is not Erlang.Pattern.Tuple tuple || !TryFoldSourceConstant(low, out var lower)
                || !TryFoldSourceConstant(high, out var upper) || x.Name != data.Name || y.Name != data.Name
                || input.Name != data.Name || start.Name != first.Name || source.Name != first.Name
                || test.Name != second.Name || value.Name != second.Name || !shift.Equals(size)
                || size.Value <= 0 || size.Value > BeamBinaryExtractRangeLimits.MaximumInferredSegmentBits
                || !BindColumnCall(ref convert) || IntegerSelectorBounds(select) is not { } bounds)
            {
                return null;
            }

            var bindings = new HashSet<string>();
            if (!BindOnce(
                bindings,
                data,
                first,
                second
            ) || tuple.Items.Any(item =>
                item is not Erlang.Pattern.Tuple nested || nested.Items.Any(leaf =>
                    !IsWildcard(leaf) && (leaf is not Erlang.Pattern.Variable variable || !BindOnce(bindings, variable)))))
            {
                return null;
            }

            return next =>
            {
                int invalid = Label();
                EmitProjectionTest(IsTuple, 1, next);
                owner.Op(TestArity, LabelTag, failure);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    owner.EmitTuplePart(1, i, 3);
                    EmitTupleArityGuard(3, ((Erlang.Pattern.Tuple)tuple.Items[i]).Items.Count, failure);
                }

                owner.EmitAtomTest(0, write.Name, failure);
                owner.Op(IsGreaterOrEqual, LabelTag, failure);
                owner.EmitTypedRegister(1, TupleTypeBits);
                owner.LiteralOperand(lower);
                owner.Op(IsLess, LabelTag, failure);
                owner.EmitTypedRegister(1, TupleTypeBits);
                owner.LiteralOperand(upper);
                EmitGeneralFrame(2, 0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(convert, location);
                EmitTotalBinaryBif(
                    ErlangOperators.Less,
                    () => owner.Operand(XRegisterTag, 0),
                    () => owner.LiteralOperand(limit),
                    1
                );
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(select, at);
                owner.EmitArithmeticLine(difference.SourceLine, ref at);
                EmitCheckedArithmetic(difference.Operator, 1);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    bounds.Min,
                    bounds.Max
                );
                owner.Operand(XRegisterTag, 0);
                owner.EmitArithmeticLine(shifted.SourceLine, ref at);
                var assertion = at;
                EmitCheckedArithmetic(shifted.Operator, 1);
                owner.EmitTypedRegister(0, NumberTypeBits);
                owner.LiteralOperand(shift);
                owner.Operand(XRegisterTag, 1);
                owner.Op(ExactEqualTest, LabelTag, invalid);
                owner.EmitTypedRegister(1, IntegerTypeBits);
                owner.LiteralOperand(check);
                owner.EmitArithmeticLine(bits.SourceLine, ref at);
                owner.BeginBinaryConstruction(
                    0,
                    1,
                    (int)size.Value,
                    0,
                    1
                );
                owner.EmitBinarySegmentPrefix(
                    field.Type,
                    1,
                    field.Unit,
                    field.Endian
                );
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.LiteralOperand(size);
                owner.EmitFrameReturn(1);

                return () =>
                {
                    Mark(invalid);
                    owner.EmitLine(assertion);
                    owner.Op(BadMatch, XRegisterTag, 1);
                };
            };
        }

        private bool TryEmitShiftedScalar(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom read },
                    BitPattern
                    {
                        Segments: [
                            {
                                Value: Erlang.Pattern.Variable field,
                                Specification:
                                {
                                    Type: BitSegmentTypes.Integer, Signed: false, Endian: BitByteOrders.Big,
                                    Unit: BitSyntaxDefaults.NumericUnit, Size: Expr.Literal { Value: Integer width }
                                } source
                            }]
                    }, _]
                } row,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal mode, Erlang.Pattern.Variable argument, _],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, Arguments: [
                        Expr.Tuple { Items: [.., Expr.Variable original] } reason]
                    } raise
                },
                var encode,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom write },
                    Erlang.Pattern.Literal { Value: Atom key }, _], Body: var seed
                }]
                || function.Clauses.Any(clause => !IsWildcard(clause.Patterns[2]))
                || read.Equals(write) || !mode.Value.Equals(read) || IsWildcard(argument)
                || original.Name != argument.Name || !owner.ResolvesErlangBif(raise)
                || reason.Items.Count < 2 || ReadConstantArguments(reason.Items.SkipLast(1)) is not { } prefix
                || width.Value <= 0 || width.Value > BeamBinaryExtractRangeLimits.MaximumInferredSegmentBits
                || (System.Numerics.BigInteger.One << (int)width.Value) - 1 > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || !TryFoldSourceConstant(seed, out var answer)
                || PlanShiftedProjection(row, field, (int)width.Value) is not { } project
                || PlanCheckedProductField(encode, write, failure) is not { } construct)
            {
                return false;
            }

            EmitPositionedRead(
                read,
                source,
                (int)width.Value,
                null,
                raise,
                prefix,
                project,
                failure
            );
            int alternative = Label();
            var failureBlock = construct(alternative);
            Mark(alternative);
            owner.EmitAtomTest(1, key.Name, failure);
            owner.EmitAtomTest(0, write.Name, failure);
            owner.EmitLiteralReturn(answer);
            failureBlock();

            return true;
        }
    }
}
