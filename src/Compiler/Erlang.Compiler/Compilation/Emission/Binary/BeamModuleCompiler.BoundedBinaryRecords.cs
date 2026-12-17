using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The positive branch in Erlang term order is not an integer proof.
        // Multiplication checks the operand. Only its normal numeric result
        // has a lower bound. The bit segment still checks the integer size.
        private bool TryEmitBoundedBinaryRecord(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater,
                        Left: Expr.Variable tested, Right: var boundary
                    }, Body: var dynamicBody
                },
                { Patterns: [Erlang.Pattern.Variable other], Guard: null, Body: var constantBody }]
                || IsWildcard(input) || IsWildcard(other) || input.Name != tested.Name
                || !ReadBound(boundary, out long lower) || lower < 0
                || ReadProviderTuple(dynamicBody) is not
                {
                    Items: [Expr.Literal dynamicTag, Expr.Bits dynamicBits,
                    Expr.Variable original]
                }
                || ReadProviderTuple(constantBody) is not
                {
                    Items: [Expr.Literal constantTag, Expr.Bits fixedBits,
                    Expr.Variable retained]
                }
                || original.Name != input.Name || retained.Name != other.Name
                || dynamicBits.Segments is not [
                {
                    Type: BitSegmentTypes.Integer, Endian: BitByteOrders.Big,
                    IsStringLiteral: false, Value: Expr.Literal { Value: Integer },
                    Size: Expr.Binary
                    {
                        Operator: ErlangOperators.Multiply, Left: Expr.Variable size,
                        Right: Expr.Literal { Value: Integer scale }
                    } multiply
                }]
                || size.Name != input.Name || scale.Value <= 0 || scale.Value > long.MaxValue
                || lower > long.MaxValue / (long)scale.Value
                || fixedBits.Segments is not [
                {
                    Type: BitSegmentTypes.Integer, Endian: BitByteOrders.Big,
                    IsStringLiteral: false, Value: Expr.Literal { Value: Integer }, Size: { } width
                } fixedSegment]
                || !ReadBound(width, out long count) || count <= 0 || fixedSegment.Unit <= 0
                || count > MaximumOptimizedIntegerBits / fixedSegment.Unit)
            {
                return false;
            }

            var computed = ReadBinaryConstruction(dynamicBits);
            var fixedFields = ReadBinaryConstruction(fixedBits);
            if (computed is not [{ Kind: BitSegmentTypes.Integer, Bytes: null, Value: Expr.Literal }]
                || fixedFields is not [
                    {
                        Kind: BitSegmentTypes.Integer, Bytes: null,
                        Value: Expr.Literal, Size: Expr.Literal { Value: Integer }
                    }])
            {
                return false;
            }

            int small = Label();
            owner.Op(IsLess, LabelTag, small);
            owner.LiteralOperand(Term.I(lower));
            owner.Operand(XRegisterTag, 0);
            var at = location;
            owner.EmitArithmeticLine(multiply.SourceLine, ref at);
            EmitCheckedArithmetic(multiply.Operator, 1);
            // A term-order comparison preserves an open type. Only its
            // numeric component is bounded before multiplication succeeds.
            owner.EmitTypedRegister(0, AnyTypeBits, lower: lower);
            owner.LiteralOperand(scale);
            owner.Operand(XRegisterTag, 1);
            Construct(
                computed,
                dynamicTag.Value,
                dynamicBits,
                at,
                2
            );
            Mark(small);
            var normalized = new Expr.Bits([fixedSegment with { Size = fixedFields[0].Size }]);
            if (SourceConstantBits820.TryRead(normalized, out var folded))
            {
                const int fields = 3;
                EmitOwnedRecordHeap(fields + 1, 1);
                owner.EmitTupleHeader(XRegisterTag, fields);
                owner.LiteralOperand(constantTag.Value);
                owner.LiteralOperand(folded);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                Construct(
                    fixedFields,
                    constantTag.Value,
                    fixedBits,
                    location,
                    1
                );
            }

            return true;

            void Construct(
                List<BinaryConstructionSegment> segments,
                Term tag,
                Expr.Bits bits,
                BeamSourceLocation previous,
                int live
            )
            {
                owner.EmitArithmeticLine(bits.SourceLine, ref previous);
                const int fields = 3;
                owner.BeginBinaryConstruction(
                    0,
                    live,
                    BinaryConstructionResultUnit(segments),
                    1,
                    segments.Count,
                    fields + 1
                );
                var segment = segments[0];
                owner.EmitBinarySegmentPrefix(
                    segment.Kind,
                    segment.Number,
                    segment.Unit,
                    segment.Endian
                );
                owner.LiteralOperand(((Expr.Literal)segment.Value).Value);
                if (segment.Size is Expr.Literal literal)
                {
                    owner.LiteralOperand(literal.Value);
                }
                else
                {
                    owner.EmitTypedRegister(1, NumberTypeBits, lower: lower * (long)scale.Value);
                }
                owner.EmitTupleHeader(XRegisterTag, fields);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }
        }

        // Shared tuple head, two distinct success paths. On the guard miss
        // the size is numeric but may still be negative or fractional. Keep
        // the original binary in X1 for every match failure, including an
        // unaligned remainder after successfully reading the prefix.
        private bool TryEmitCheckedBinaryPrefix(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [var preferred], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater,
                        Left: Expr.Variable tested, Right: var boundary
                    }, Body: Expr.Variable whole
                },
                {
                    Patterns: [var fallback], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Value: Expr.Variable source, Pattern: BitPattern
                            {
                                Segments: [
                                {
                                    Value: Erlang.Pattern.Variable selected,
                                    Specification: { Type: BitSegmentTypes.Binary, Size: Expr.Variable size } prefix
                                },
                                { Value: var ignored, Specification: { Type: BitSegmentTypes.Binary, Size: null } suffix }
                        ]
                            }
                        } match, Expr.Variable result]
                    }
                }]
                || ReadEventRecord(preferred) is not { Alias: null, Fields.Count: 2 } left
                || ReadEventRecord(fallback) is not { Alias: null, Fields.Count: 2 } right
                || !left.Tag.Equals(right.Tag) || left.Count != right.Count
                || !left.Fields.TryGetValue(whole.Name, out int data)
                || !left.Fields.TryGetValue(tested.Name, out int length) || data >= length
                || !right.Fields.TryGetValue(source.Name, out int from) || from != data
                || !right.Fields.TryGetValue(size.Name, out int width) || width != length
                || IsWildcard(selected) || right.Fields.ContainsKey(selected.Name)
                || result.Name != selected.Name || !IsEffectWildcard(ignored)
                || prefix.Unit != BitSyntaxDefaults.BinaryUnit || suffix.Unit != BitSyntaxDefaults.BinaryUnit
                || !ReadBound(boundary, out long limit))
            {
                return false;
            }

            int slice = Label();
            int bad = Label();
            EmitDetailRecordTest(
                0,
                left.Count,
                left.Tag,
                failure
            );
            owner.EmitTuplePart(0, data, 1);
            owner.EmitTuplePart(0, length, 0);
            owner.Op(IsLess, LabelTag, slice);
            owner.LiteralOperand(Term.I(limit));
            owner.Operand(XRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(slice);
            owner.Op(StartBinaryMatch, LabelTag, bad);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Op(GetBinarySegment, LabelTag, bad);
            owner.EmitMatchContext(2);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTypedRegister(0, NumberTypeBits, upper: limit);
            owner.Operand(BeamWire.UnsignedTag, prefix.Unit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBitMatchHeader(
                2,
                bad,
                3,
                0,
                suffix.Unit
            );
            owner.instructions.WriteByte(Return);
            EmitColumnMatchFailure(
                bad,
                match,
                XRegisterTag,
                1
            );

            return true;
        }
    }
}
