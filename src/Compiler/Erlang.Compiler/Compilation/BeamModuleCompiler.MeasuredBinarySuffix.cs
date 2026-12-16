using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadMeasuredFinalByte(
            Clause row,
            Erlang.Pattern.Variable tag,
            Erlang.Pattern.Variable count,
            Erlang.Pattern.Variable data
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable shift], Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable width, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus,
                                Left: Expr.Call measure, Right: Expr.Literal { Value: Integer amount }
                            } difference
                        },
                Expr.Match
                        {
                            Pattern: BitPattern
                            {
                                Segments: [
                                {
                                    Value: Erlang.Pattern.Variable prefix, Specification:
                                    {
                                        Type: BitSegmentTypes.Binary,
                                        Unit: BitSyntaxDefaults.BinaryUnit, Size: Expr.Variable length
                                    }
                                },
                                { Value: Erlang.Pattern.Variable last } segment]
                            }, Value: Expr.Variable source
                        } match,
                Expr.Call
                        {
                            Arguments: [Expr.Variable context, Expr.List
                            {
                                Tail: null, Items: [
                    Expr.Variable pad, Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Call convert,
                                    Right: Expr.List
                                    {
                                        Tail: null, Items: [
                            Expr.Binary
                                        {
                                            Operator: ErlangOperators.ShiftLeft, Right: Expr.Variable b,
                                            Left: Expr.Binary
                                            {
                                                Operator: ErlangOperators.ShiftRight,
                                                Left: Expr.Variable value, Right: Expr.Variable a
                                            } right
                                        } left]
                                    }
                                } append]
                            },
                    Expr.Binary
                            {
                                Operator: ErlangOperators.Plus, Left: Expr.Literal { Value: Integer increment },
                                Right: Expr.Call total
                            } addition]
                        } finish]
                    }
                }
                || !DistinctBindings(
                    tag,
                    count,
                    data,
                    shift,
                    width,
                    prefix,
                    last
                ) || length.Name != width.Name || source.Name != data.Name
                || context.Name != tag.Name || pad.Name != count.Name || a.Name != shift.Name || b.Name != shift.Name || value.Name != last.Name
                || amount.Value.Sign < 0 || amount.Value > MaximumBitSize || !IsUnsignedByte(segment.Specification)
                || !IsUnaryBif(measure, AutoImportNames.ByteSize, data) || !IsUnaryBif(total, AutoImportNames.ByteSize, data)
                || !IsUnaryBif(convert, AutoImportNames.BinaryToList, prefix) || !HasOrdinaryClosedTryTarget(finish))
            {
                return null;
            }

            return () =>
            {
                int invalid = Label();
                owner.EmitCallLine(measure, owner.lastEmittedLine);
                EmitSizeInstruction(measure.Function, 0, 3);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 3);
                var at = owner.lastEmittedLine;
                owner.EmitArithmeticLine(difference.SourceLine, ref at);
                EmitCheckedArithmetic(difference.Operator, 4);
                EmitCursorLengthValue(3);
                owner.LiteralOperand(amount);
                owner.Operand(XRegisterTag, 3);
                // byte_size/1 succeeded. A partial last octet can still fail the exact-width match.
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 4);
                owner.Op(GetBinarySegment, LabelTag, invalid);
                owner.EmitMatchContext(4);
                owner.Operand(BeamWire.UnsignedTag, 5);
                owner.EmitTypedRegister(
                    3,
                    IntegerTypeBits,
                    -(long)amount.Value,
                    MaximumBitSize - (long)amount.Value
                );
                owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(XRegisterTag, 3);
                owner.BerMatch(invalid, 4, 8);
                owner.BerEnsure(BitSyntaxDefaults.BinaryUnit);
                owner.BerRead(5, BitSyntaxDefaults.BinaryUnit, 5);
                EmitFrameAllocation(6, 4);
                SaveOutgoingX(5, 0);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                owner.MoveToX0(XRegisterTag, 3);
                at = EmitBranchCall(convert with
                {
                    Module = ErlangModuleNames.Module
                }, at);
                owner.EmitArithmeticLine(right.SourceLine, ref at);
                EmitCheckedArithmetic(right.Operator, 1);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    byte.MinValue,
                    byte.MaxValue,
                    YRegisterTag
                );
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.EmitArithmeticLine(left.SourceLine, ref at);
                EmitCheckedArithmetic(left.Operator, 2);
                owner.EmitTypedRegister(1, IntegerTypeBits);
                owner.EmitTypedRegister(2, IntegerTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(2, 2);
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    null,
                    0,
                    1
                );
                EmitRangeTrim(1, 3);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
                owner.EmitCallLine(total, at);
                EmitSizeInstruction(total.Function, 0, 1);
                // The original source is only known to be matchable. bs_match refines the context, not this saved value.
                owner.EmitTypedRegister(0, MatchableTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 1);
                at = owner.lastEmittedLine;
                owner.EmitArithmeticLine(addition.SourceLine, ref at);
                EmitCheckedArithmetic(addition.Operator, 2);
                EmitCursorLengthValue(1);
                owner.LiteralOperand(increment);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(4, 2);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    null,
                    0,
                    0
                );
                EmitFormatCons(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(2, 0);
                EmitProtectedProjectionTail(finish, 3, at);
                Mark(invalid);
                if (match.SourceLine > 0)
                {
                    owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
                }

                owner.Op(BadMatch, XRegisterTag, 2);
            };
        }

        private bool TryEmitMeasuredBinarySuffix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable count,
                    Erlang.Pattern.Variable data], Body: Expr.Case
                    {
                        Value: Expr.Variable selector, Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Call guard,
                                Right: Expr.Literal { Value: Integer size }
                            }, Patterns: [Erlang.Pattern.Literal { Value: Integer selected }],
                            Body: Expr.Call { Arguments: [Expr.Variable first, var literal, var length] } empty
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer same }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable result, Value: Expr.Bits
                                    {
                                        Segments: [
                                        { Value: Expr.Variable prefix } header,
                                        {
                                            Type: BitSegmentTypes.Binary, Size: null,
                                            Unit: BitSyntaxDefaults.BinaryUnit, Value: Expr.Variable body
                                        } payload]
                                    } bits
                                },
                            Expr.Call { Arguments: [Expr.Variable second, Expr.Variable binary, Expr.Call measure] } finish]
                            }
                        },
                        var fallback]
                    }
                    }]
                || !DistinctBindings(
                    tag,
                    count,
                    data,
                    result
                ) || !selected.Equals(same) || !IsUnsignedByte(header)
                || !IsUnaryBif(guard, AutoImportNames.ByteSize, data) || !IsUnaryBif(measure, AutoImportNames.ByteSize, result)
                || selector.Name != count.Name || prefix.Name != count.Name || body.Name != data.Name
                || first.Name != tag.Name || second.Name != tag.Name || binary.Name != result.Name
                || !TryFoldSourceConstant(literal, out var defaultValue) || !TryFoldSourceConstant(length, out var defaultLength)
                || !HasOrdinaryClosedTryTarget(empty) || !HasOrdinaryClosedTryTarget(finish)
                || ReadMeasuredFinalByte(
                    fallback,
                    tag,
                    count,
                    data
                ) is not { } last)
            {
                return false;
            }

            var segments = ReadBinaryConstruction(new Expr.Bits([header with { Value = new Expr.Literal(selected) }, payload]));
            if (segments is not [{ Bytes: not null }, { Kind: BitSegmentTypes.Binary, Size: Expr.Literal suffix }])
            {
                return false;
            }

            int build = Label();
            int otherwise = Label();
            EmitColumnComparison(1, selected, otherwise);
            EmitSizeInstruction(guard.Function, build, 3);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, build);
            EmitCursorLengthValue(1);
            owner.LiteralOperand(size);
            owner.EmitConstant(defaultLength, 2);
            owner.EmitConstant(defaultValue, 1);
            EmitPreparedTail(empty, location);
            Mark(build);
            var at = owner.lastEmittedLine;
            owner.EmitArithmeticLine(bits.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                3,
                BinaryConstructionResultUnit(segments),
                1,
                segments.Count
            );
            EmitBinaryConstructionSegment(segments[0]);
            EmitBinaryConstructionSegment(segments[1]);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(suffix.Value);
            owner.EmitCallLine(measure, at);
            EmitSizeInstruction(measure.Function, 0, 2);
            // bs_create_bin returns a bitstring with the GCD of the fixed prefix and the appended segment units.
            owner.EmitTypedRegister(1, MatchableTypeBits, unit: (int)BinaryConstructionResultUnit(segments));
            owner.Operand(XRegisterTag, 2);
            EmitPreparedTail(finish, owner.lastEmittedLine);
            Mark(otherwise);
            last();

            return true;
        }
    }
}
