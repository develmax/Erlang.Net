using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private const int BinaryConstructionSegmentOperands = 6;
    private const int MaximumBinaryConstructionUnit = 256;
    private const int WideIntegerSignFillBits = 64;
    private const int MaximumOptimizedIntegerBits = 1 << 24;
    private const string BinaryStringSegment = "string";
    private const string BinaryAppendSegment = "append";
    private const string BinaryPrivateAppendSegment = "private_append";

    private static bool ContainsComputedBits(Expr expression) =>
        expression is Expr.BinaryComprehension
        || expression is Expr.Bits bits && !AttributeLiteral.TryNormalizeConstant(bits, out _)
        || expression is not Expr.Fun { SelfName: not null }
            && LocalFunctionEntries.Children(expression).Any(ContainsComputedBits);

    private sealed record BinaryConstructionSegment(
        string Kind,
        int Number,
        int Unit,
        string Endian,
        Expr Value,
        Expr Size,
        byte[]? Bytes,
        int? PartialBitLength = null
    );

    private void BeginBinaryConstruction(
        int failure,
        int live,
        BigInteger unit,
        int destination,
        int segmentCount,
        int heapWords = 0
    )
    {
        Op(CreateBinary, LabelTag, failure);
        Operand(BeamWire.UnsignedTag, heapWords);
        Operand(BeamWire.UnsignedTag, live);
        Operand(BeamWire.UnsignedTag, unit);
        Operand(XRegisterTag, destination);
        instructions.WriteByte(ExtendedListOperand);
        Operand(BeamWire.UnsignedTag, segmentCount * BinaryConstructionSegmentOperands);
    }

    private void EmitBinarySegmentPrefix(
        string kind,
        int number,
        int unit,
        string endian
    )
    {
        Operand(AtomTag, Intern(kind));
        Operand(BeamWire.UnsignedTag, number);
        Operand(BeamWire.UnsignedTag, unit);
        LiteralOperand(endian == BitByteOrders.Big
            || kind is BitSegmentTypes.Utf8 or BitSegmentTypes.Binary or BinaryAppendSegment
            ? Nil.Value : Term.List(Term.A(endian)));
    }

    private sealed partial class GeneralEmitter
    {

        // Build the binary before opening a frame. A failed conversion is
        // observable and must not be confused with an empty converted list.
        private bool TryEmitDecodedHeadRetry(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 1
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, 1))
                || function.IsInlineFailure || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable index], Body: Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.BinaryToTerm, Arguments: [Expr.Bits bits] } decode,
                            Clauses: [
                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom stop }], Body: Expr.Literal same },
                            {
                                Guard: null, Patterns: [Pattern.Variable output], Body: Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Function: AutoImportNames.Hd, Arguments: [
                                    Expr.Call { Function: AutoImportNames.AtomToList, Arguments: [Expr.Variable read] } convert]
                                    } head,
                                    Clauses: [
                                    {
                                        Patterns: [Pattern.Literal { Value: Integer marker }],
                                        Guard: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Greater, Left: Expr.Variable checkedInput,
                                            Right: Expr.Literal { Value: Integer limit }
                                        },
                                        Body: Expr.Call
                                        {
                                            Module: null, DynamicRemote: false, Arguments: [Expr.Binary
                                            {
                                                Operator: ErlangOperators.Minus, Left: Expr.Variable initial,
                                                Right: Expr.Literal { Value: Integer step }
                                            } update]
                                        } retry
                                    },
                                    { Guard: null, Patterns: [Pattern.Literal alternative], Body: Expr.Literal fallback },
                                    { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Variable keep }]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(index, output) || !owner.ResolvesErlangBif(decode)
                || !owner.ResolvesErlangBif(convert) || !owner.ResolvesErlangBif(head)
                || !same.Value.Equals(stop) || !marker.Equals(alternative.Value) || read.Name != output.Name
                || keep.Name != output.Name || initial.Name != index.Name || checkedInput.Name != index.Name || retry.Function != function.Name
                || !HasOnlyLocalCalls(
                    function,
                    1,
                    (_, call) => ReferenceEquals(retry, call)
                    || call.Arguments[0] is Expr.Call producer && !producer.DynamicRemote && LocalNumericReturn(producer)
                ))
            {
                return false;
            }

            var segments = ReadBinaryConstruction(bits);
            if (segments.Count == 0 || !segments.Any(segment => segment.Bytes is null)
                || segments.Any(segment => segment.Bytes is null && (segment.Kind != BitSegmentTypes.Integer
                    || segment.Value is not Expr.Variable value || value.Name != index.Name
                    || segment.Size is not Expr.Literal { Value: Integer { Value.Sign: > 0 } })))
            {
                return false;
            }

            int different = Label();
            int exit = Label();
            int retained = Label();
            var at = location;
            owner.EmitArithmeticLine(bits.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                1,
                BinaryConstructionResultUnit(segments),
                1,
                segments.Count
            );
            foreach (var segment in segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    owner.EmitTypedRegister(0, NumberTypeBits);
                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }
            }

            EmitFrameAllocation(2, 2);
            owner.EmitSlotKills([0]);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(decode with { Module = ErlangModuleNames.Module }, at);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(0, stop.Name, different);
            owner.EmitFrameReturn(2);
            Mark(different);
            at = EmitBranchCall(convert with { Module = ErlangModuleNames.Module }, at);
            owner.EmitCallLine(head, at);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, head.Function, 1));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, retained);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ProperListEntryFacts.MaximumAtomCharacter
            );
            owner.LiteralOperand(marker);
            owner.Op(IsLess, LabelTag, exit);
            owner.LiteralOperand(limit);
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            owner.EmitArithmeticLine(update.SourceLine, ref at);
            EmitCheckedArithmetic(update.Operator, 0);
            owner.EmitTypedRegister(
                1,
                NumberTypeBits,
                lower: TermOrderLowerBound(limit),
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(retry, 2, at);
            Mark(exit);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(retained);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        // A private binary argument can be sized in place before the
        // constructor. A non-binary caller must retain its own failure path.
        private bool TryEmitMeasuredBinaryInput(FunctionDefinition function, Clause clause, Expr.Bits bits)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || clause.Patterns is not [Pattern.Variable input] || IsWildcard(input)
                || bits.Segments.Count != 2
                || bits.Segments[0].Value is not Expr.Call
                {
                    Function: AutoImportNames.ByteSize, DynamicRemote: false,
                    Arguments: [Expr.Variable source]
                } measure
                || source.Name != input.Name || !owner.ResolvesErlangBif(measure)
                || bits.Segments[1].Value is not Expr.Variable payload || payload.Name != source.Name)
            {
                return false;
            }

            var segments = ReadBinaryConstruction(bits);
            if (segments is not [
                { Kind: BitSegmentTypes.Integer, Size: Expr.Literal { Value: Integer { Value.Sign: > 0 } } } length,
                {
                    Kind: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit,
                    Size: Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } }
                } data
                ]
                || !HasBinaryLocalArgument(
                    function,
                    binaryRecursion: null,
                    trackGuardedBinaryInputs: true,
                    trackBinaryConstructors: true
                ))
            {
                return false;
            }

            EmitStateByteSize(
                measure,
                0,
                1,
                1
            );
            EmitBinaryConstructionHeader(
                bits,
                segments,
                2,
                null,
                CallLocation(measure, location)
            );
            EmitBinaryConstructionSegment(length);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            EmitDirectOperand(clause, length.Size);
            EmitBinaryConstructionSegment(data);
            owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            EmitDirectOperand(clause, data.Size);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitDirectBits(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Body: Expr.Bits bits } clause]
                || !HasUnconditionalParameters(clause) || AttributeLiteral.TryNormalizeConstant(bits, out _))
            {
                return false;
            }

            if (TryEmitMeasuredBinaryInput(function, clause, bits) || TryEmitDirectMeasuredRecord(clause, bits))
            {
                return true;
            }
            if (!bits.Segments.All(segment => IsCallOperand(segment.Value)
                && (segment.Size is null || IsCallOperand(segment.Size))))
            {
                return false;
            }

            var segments = ReadBinaryConstruction(bits);
            int live = segments.Where(segment => segment.Bytes is null)
                .SelectMany(segment => new[] { segment.Value, segment.Size }).OfType<Expr.Variable>()
                .Select(variable => ArgumentRegister(clause, variable.Name) + 1).DefaultIfEmpty(0).Max();
            EmitBinaryConstructionHeader(
                bits,
                segments,
                live,
                null
            );
            foreach (var segment in segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    // Keep the numeric union when arithmetic and integer-only
                    // producers meet. A float can still fail the integer store.
                    if (segment is { Kind: BitSegmentTypes.Integer, Value: Expr.Variable value }
                        && ArgumentRegister(clause, value.Name) is int input && input >= 0
                        && (owner.layoutProbeSource ?? owner) is { } facts
                        && facts.HasNumericEntryFact((function.Name, function.Arity), input)
                        && !facts.HasIntegerEntryFact((function.Name, function.Arity), input))
                    {
                        owner.EmitTypedRegister(input, NumberTypeBits);
                    }
                    else
                    {
                        EmitDirectOperand(clause, segment.Value);
                    }

                    EmitDirectOperand(clause, segment.Size);
                }
            }
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void EmitBits(Expr.Bits bits, int? failure, int? writablePrefix = null)
        {
            var segments = ReadBinaryConstruction(bits);
            var slots = new List<(int? Value, int? Size)>(segments.Count);
            // A final call can feed bs_create_bin directly if no size expression
            // needs to run between the call and construction.
            bool lastValueInX0 = failure is null && writablePrefix is null
                && segments.LastOrDefault() is
                {
                    Bytes: null, Value: Expr.Call, Size: Expr.Literal
                };
            for (int index = 0; index < segments.Count; index++)
            {
                var segment = segments[index];
                if (failure is null && index + 1 < segments.Count
                    && TryEmitMeasuredRecordSegments(segment, segments[index + 1], out var measured))
                {
                    slots.Add((measured.Size, null));
                    slots.Add((measured.Value, null));
                    index++;
                    continue;
                }
                if (lastValueInX0 && index == segments.Count - 1)
                {
                    Expression(segment.Value);
                    slots.Add((null, null));
                    continue;
                }

                slots.Add(segment.Bytes is null
                    ? (GuardSlot(segment.Value, failure), GuardSlot(segment.Size, failure))
                    : (null, null));
            }

            if (writablePrefix is int prefix)
            {
                for (int index = 0; index < segments.Count; index++)
                {
                    var segment = segments[index];
                    segments[index] = segment with
                    {
                        Kind = segment.Kind == BinaryAppendSegment ? BitSegmentTypes.Binary : segment.Kind,
                        Number = segment.Number == 0 ? 0 : segment.Number + 1
                    };
                }

                segments.Insert(
                    0,
                    new(
                        BinaryPrivateAppendSegment,
                        1,
                        BitSyntaxDefaults.BitStringUnit,
                        BitByteOrders.Big,
                        new Expr.Literal(Nil.Value),
                        new Expr.Literal(Term.A(BitSizeAtoms.All)),
                        null
                    )
                );
                slots.Insert(0, (prefix, null));
            }

            EmitBinaryConstructionHeader(
                bits,
                segments,
                lastValueInX0 ? 1 : 0,
                failure
            );
            for (int index = 0; index < segments.Count; index++)
            {
                var segment = segments[index];
                if (!EmitBinaryConstructionSegment(segment))
                {
                    if (lastValueInX0 && index == segments.Count - 1)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        GuardOperand(segment.Value, slots[index].Value);
                    }
                    GuardOperand(segment.Size, slots[index].Size);
                }
            }
        }

        private bool TryEmitMeasuredRecordSegments(
            BinaryConstructionSegment measurement,
            BinaryConstructionSegment data,
            out (int Size, int Value) slots)
        {
            slots = default;
            if (ReadMeasuredRecordSegments(measurement, data) is not { } measured
                || !variables.ContainsKey(measured.Input.Name))
            {
                return false;
            }

            // Both accesses read the same immutable record. The first access
            // still performs its original validation before the size operation.
            int value = ValueSlot(measured.Field, null);
            int size = Slot();
            owner.EmitCallLine(measured.Call, owner.lastEmittedLine);
            EmitSizeInstruction(measured.Call.Function, 0, ReceiveGuardLiveRegisters);
            owner.Operand(YRegisterTag, value);
            owner.Operand(YRegisterTag, size);
            slots = (size, value);

            return true;
        }

        private (Expr.Call Call, Expr.RecordAccess Field, Expr.Variable Input)? ReadMeasuredRecordSegments(
            BinaryConstructionSegment measurement, BinaryConstructionSegment data)
        {
            if (measurement is not
                {
                    Kind: BitSegmentTypes.Integer, Size: Expr.Literal,
                    Value: Expr.Call
                    {
                        DynamicRemote: false, Function: AutoImportNames.ByteSize or AutoImportNames.BitSize,
                        Arguments: [Expr.RecordAccess { Value: Expr.Variable input } read]
                    } source
                }
                || data is not
                {
                    Kind: BitSegmentTypes.Binary, Size: Expr.Literal,
                    Value: Expr.RecordAccess { Value: Expr.Variable other } repeated
                }
                || input.Name != other.Name || read.Name != repeated.Name || read.Arity != repeated.Arity
                || read.Index != repeated.Index)
            {
                return null;
            }

            Expr.Call call = owner.ResolveImportedCall(source, entries);

            return owner.ResolvesErlangBif(call) ? (call, read, input) : null;
        }

        private bool TryEmitDirectMeasuredRecord(Clause clause, Expr.Bits bits)
        {
            if (clause.Patterns is not [Pattern.Variable parameter]
                || bits.Segments.Count != 2)
            {
                return false;
            }
            var segments = ReadBinaryConstruction(bits);
            if (segments is not [var size, var value]
                || ReadMeasuredRecordSegments(size, value) is not { } measured
                || measured.Input.Name != parameter.Name)
            {
                return false;
            }

            int failure = Label();
            EmitDetailRecordTest(
                0,
                measured.Field.Arity,
                Term.A(measured.Field.Name),
                failure
            );
            owner.EmitTuplePart(0, measured.Field.Index, 0);
            owner.EmitCallLine(measured.Call, location);
            EmitSizeInstruction(measured.Call.Function, 0, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBinaryConstructionHeader(
                bits,
                segments,
                2,
                null,
                CallLocation(measured.Call, location)
            );
            EmitBinaryConstructionSegment(size);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            EmitDirectOperand(clause, size.Size);
            EmitBinaryConstructionSegment(value);
            owner.EmitTypedRegister(0, MatchableTypeBits);
            EmitDirectOperand(clause, value.Size);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }

        // A successful bit_size proves that starting the match cannot
        // fail. Keep the input intact for badmatch until the whole suffix
        // has been checked. Only then reuse its register for arithmetic.
        private bool TryEmitSizedWordSuffix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable word, Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Pattern.Variable width, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus,
                                    Left: Expr.Call
                                    {
                                        Function: AutoImportNames.BitSize, DynamicRemote: false,
                                        Arguments: [Expr.Variable sized]
                                    } size, Right: var total
                                } difference
                            },
                        Expr.Match
                            {
                                Pattern: BitPattern
                                {
                                    Segments: [
                                    {
                                        Value: Pattern.Variable prefix, Specification:
                                        {
                                            Type: BitSegmentTypes.Binary,
                                            Unit: BitSyntaxDefaults.BitStringUnit, Size: Expr.Variable leading
                                        }
                                    },
                                    { Value: Pattern.Variable high, Specification: var left },
                                    { Value: Pattern.Variable low, Specification: var right }
                        ]
                                }, Value: Expr.Variable source
                            } match,
                        Expr.Match
                            {
                                Pattern: Pattern.Variable lowBits, Value: Expr.Binary
                                { Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable whole, Right: var lowMask } first
                            },
                        Expr.Match
                            {
                                Pattern: Pattern.Variable highBits, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.BitwiseAnd, Left: Expr.Binary
                                    { Operator: ErlangOperators.ShiftRight, Left: Expr.Variable original, Right: var shift } shifted,
                                    Right: var highMask
                                } second
                            },
                        Expr.Bits
                            {
                                Segments: [
                                {
                                    Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BitStringUnit,
                                    Value: Expr.Variable copied, Size: Expr.Variable length
                                },
                            var top, var bottom
                        ]
                            } binary
                    ]
                        }
                    }] || !owner.ResolvesErlangBif(size)
                || !DistinctBindings(
                    word,
                    input,
                    width,
                    prefix,
                    high,
                    low,
                    lowBits,
                    highBits
                )
                || sized.Name != input.Name || input.Name != source.Name || leading.Name != width.Name
                || length.Name != width.Name || copied.Name != prefix.Name
                || whole.Name != word.Name || original.Name != word.Name
                || !UnsignedField(left, out int highWidth) || !UnsignedField(right, out int lowWidth)
                || !UnsignedField(top, out int topWidth) || !UnsignedField(bottom, out int bottomWidth)
                || highWidth != topWidth || lowWidth != bottomWidth
                || !TryFoldSourceConstant(total, out var count) || !count.Equals(Term.I(highWidth + lowWidth))
                || !TryFoldSourceConstant(shift, out var distance) || !distance.Equals(Term.I(lowWidth))
                || !TryFoldSourceConstant(lowMask, out var lowBound) || !lowBound.Equals(Term.I(Mask(lowWidth)))
                || !TryFoldSourceConstant(highMask, out var highBound) || !highBound.Equals(Term.I(Mask(highWidth)))
                || !IsXor(top.Value, high, highBits) || !IsXor(bottom.Value, low, lowBits))
            {
                return false;
            }

            int tailWidth = highWidth + lowWidth;
            int bad = Label();
            owner.EmitCallLine(size, location);
            owner.GcArithmetic(
                GcBifOne,
                size.Function,
                2,
                2,
                (XRegisterTag, 1, 0)
            );
            var at = CallLocation(size, location);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            EmitCheckedArithmetic(difference.Operator, 3);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.LiteralOperand(count);
            owner.Operand(XRegisterTag, 2);
            EmitMeasuredPrefixMatch(
                1,
                2,
                3,
                4,
                3,
                4,
                BitSyntaxDefaults.BitStringUnit,
                tailWidth,
                bad
            );
            const int exactOperands = 2;
            const int fieldOperands = 6;
            EmitBitMatchHeader(
                3,
                bad,
                exactOperands + 2 * fieldOperands,
                tailWidth,
                null
            );
            EmitBitSegment(
                left,
                highWidth,
                5,
                XRegisterTag,
                5
            );
            EmitBitSegment(
                right,
                lowWidth,
                6,
                XRegisterTag,
                6
            );

            // The mask checks the original integer. Only subsequent uses
            // can assume an integer input. Both fields are still live.
            const int live = 7;
            owner.EmitArithmeticLine(first.SourceLine, ref at);
            EmitCheckedArithmetic(first.Operator, live);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(lowBound);
            owner.Operand(XRegisterTag, 1);
            IntegerOperation(shifted, distance);
            IntegerOperation(second, highBound);
            Combine(
                (Expr.Binary)top.Value,
                highWidth,
                5,
                0
            );
            Combine(
                (Expr.Binary)bottom.Value,
                lowWidth,
                6,
                1
            );

            var segments = ReadBinaryConstruction(binary);
            EmitBinaryConstructionHeader(
                binary,
                segments,
                5,
                null,
                at
            );
            EmitBinaryConstructionSegment(segments[0]);
            owner.EmitTypedRegister(4, MatchableTypeBits, unit: BitSyntaxDefaults.BitStringUnit);
            WidthOperand();
            WriteWord(segments[1], highWidth, 0);
            WriteWord(segments[2], lowWidth, 1);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 1);

            return true;

            static bool UnsignedField(BitSegment field, out int bits)
            {
                bits = FixedSize(field) ?? 0;

                return field is
                {
                    Type: BitSegmentTypes.Integer, Signed: false, Endian: BitByteOrders.Big,
                    Unit: BitSyntaxDefaults.NumericUnit
                } && bits > 0 && bits < sizeof(long) * BitSyntaxDefaults.BinaryUnit;
            }

            static long Mask(int bits) => (long)((1UL << bits) - 1);

            static bool IsXor(Expr value, Pattern.Variable field, Pattern.Variable part) =>
                value is Expr.Binary { Operator: ErlangOperators.BitwiseXor, Left: Expr.Variable a, Right: Expr.Variable b }
                    && field.Name == a.Name && part.Name == b.Name;

            void WidthOperand() => owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                -tailWidth,
                MaximumBitSize - tailWidth
            );

            void IntegerOperation(Expr.Binary operation, Term parameter)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitCheckedArithmetic(operation.Operator, live);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.LiteralOperand(parameter);
                owner.Operand(XRegisterTag, 0);
            }

            void Combine(
                Expr.Binary operation,
                int bits,
                int field,
                int destination
            )
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitCheckedArithmetic(operation.Operator, live);
                owner.EmitTypedRegister(
                    field,
                    IntegerTypeBits,
                    0,
                    Mask(bits)
                );
                owner.EmitTypedRegister(
                    destination,
                    IntegerTypeBits,
                    0,
                    Mask(bits)
                );
                owner.Operand(XRegisterTag, destination);
            }

            void WriteWord(BinaryConstructionSegment segment, int bits, int register)
            {
                EmitBinaryConstructionSegment(segment);
                owner.EmitTypedRegister(
                    register,
                    IntegerTypeBits,
                    0,
                    Mask(bits)
                );
                owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
            }
        }

        private void EmitMeasuredPrefixMatch(
            int input,
            int width,
            int context,
            int prefix,
            int live,
            int afterStart,
            int unit,
            int subtracted,
            int failure
        )
        {
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(XRegisterTag, input);
            owner.Operand(XRegisterTag, context);
            owner.Op(GetBinarySegment, LabelTag, failure);
            owner.EmitMatchContext(context);
            owner.Operand(BeamWire.UnsignedTag, afterStart);
            owner.EmitTypedRegister(
                width,
                IntegerTypeBits,
                -subtracted,
                MaximumBitSize - subtracted
            );
            owner.Operand(BeamWire.UnsignedTag, unit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, prefix);
        }

        // Two clauses that extract the same dynamic prefix can share
        // their match context. The literal test keeps a separate failure
        // edge because it may still select the following guarded clause.
        private sealed record MeasuredPrefixPlan(
            Action Emit,
            Expr.Tuple Packet,
            int ErrorArity,
            Term Rejected,
            string Payload,
            string Kind,
            SortedSet<int> Accepted
        );

        private bool TryEmitSharedMeasuredPrefix(FunctionDefinition function)
        {
            if (ReadSharedMeasuredPrefix(function) is not { } plan)
            {
                return false;
            }

            plan.Emit();

            return true;
        }

        private MeasuredPrefixPlan? ReadSharedMeasuredPrefix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Pattern.Variable width, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Call size,
                                    Right: Expr.Literal { Value: Integer { Value.IsOne: true } }
                                } subtract
                            },
                        Expr.Case
                            {
                                Value: Expr.Variable source, Clauses: [
                                {
                                    Guard: null, Patterns: [BitPattern
                                    {
                                        Segments: [
                                        { Value: Pattern.Variable first, Specification: var leading },
                                        { Value: Pattern.Literal { Value: Integer sentinel }, Specification: var marker }
                            ]
                                    }], Body: Expr.Call recur
                                },
                                {
                                    Guard: { } guard, Patterns: [BitPattern
                                    {
                                        Segments: [
                                        { Value: Pattern.Variable prefix, Specification: var repeated },
                                        { Value: Pattern.Variable kind, Specification: var field }
                            ]
                                    }], Body: Expr.Case
                                    {
                                        Value: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Greater, Left: Expr.Call measure,
                                            Right: Expr.Literal { Value: Integer limit }
                                        }, Clauses: [
                                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom yes }], Body: var overflow },
                                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom no }], Body: var packet }
                                ]
                                    }
                                },
                                { Guard: null, Patterns: [Pattern.Variable fallback], Body: var other }
                        ]
                            }
                    ]
                        }
                    }] || !DistinctBindings(input, width, first) || !DistinctBindings(
                        input,
                        width,
                        prefix,
                        kind
                    )
                || !IsWildcard(fallback) && !DistinctBindings(input, width, fallback)
                || source.Name != input.Name || !IsDirectStateBif(size, AutoImportNames.ByteSize, input.Name)
                || !IsDirectStateBif(measure, AutoImportNames.ByteSize, prefix.Name)
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name || !MatchesVariables(recur.Arguments, first)
                || !IsPrefix(leading, width.Name) || !IsPrefix(repeated, width.Name)
                || !IsByte(marker) || !IsByte(field) || sentinel.Value < 0 || sentinel.Value > byte.MaxValue
                || limit.Value < 0 || limit.Value >= MaximumBitSize || yes.Name != ErlangBooleanAtoms.True || no.Name != ErlangBooleanAtoms.False
                || !TryFoldSourceConstant(Expand(other), out var rejected)
                || Expand(packet) is not Expr.Tuple success || Expand(overflow) is not Expr.Tuple failure
                || failure.Items is not [.., Expr.Tuple { Items: [var failureTag, Expr.Call repeatedSize] }]
                || !IsDirectStateBif(repeatedSize, AutoImportNames.ByteSize, prefix.Name)
                || !TryFoldSourceConstant(failureTag, out var error)
                || ReadConstantArguments(failure.Items.SkipLast(1)) is not { } fields
                || success.Items.Any(value => value is Expr.Variable variable
                    ? variable.Name != prefix.Name && variable.Name != kind.Name : !TryFoldSourceConstant(value, out _)))
            {
                return null;
            }

            var accepted = new SortedSet<int>();
            if (!ReadTests(guard) || accepted.Count < 2 || accepted.Contains((int)sentinel.Value))
            {
                return null;
            }

            return new MeasuredPrefixPlan(
                Emit,
                success,
                failure.Items.Count,
                rejected,
                prefix.Name,
                kind.Name,
                accepted
            );

            void Emit()
            {
                int compare = Label();
                int selected = Label();
                int within = Label();
                int reject = Label();
                if (HasBinaryLocalArgument(
                    function,
                    recur,
                    trackGuardedBinaryInputs: true,
                    trackRemainders: true
                ))
                {
                    EmitStateByteSize(
                        size,
                        0,
                        1,
                        1
                    );
                }
                else
                {
                    owner.EmitCallLine(size, location);
                    owner.GcArithmetic(
                        GcBifOne,
                        size.Function,
                        1,
                        1,
                        (XRegisterTag, 0, 0)
                    );
                }

                var at = CallLocation(size, location);
                owner.EmitArithmeticLine(subtract.SourceLine, ref at);
                EmitCheckedArithmetic(subtract.Operator, 2);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    MaximumBitSize
                );
                owner.LiteralOperand(Term.I(1));
                owner.Operand(XRegisterTag, 1);
                EmitMeasuredPrefixMatch(
                    0,
                    1,
                    0,
                    1,
                    2,
                    2,
                    BitSyntaxDefaults.BinaryUnit,
                    1,
                    reject
                );
                const int atLeastOperands = 3;
                const int integerOperands = 6;
                EmitBitMatchHeader(
                    0,
                    reject,
                    atLeastOperands + integerOperands,
                    BitSyntaxDefaults.BinaryUnit,
                    BitSyntaxDefaults.BitStringUnit
                );
                EmitBitSegment(
                    field,
                    BitSyntaxDefaults.BinaryUnit,
                    2,
                    XRegisterTag,
                    2
                );
                owner.Op(ExactEqualTest, LabelTag, compare);
                KindOperand();
                owner.LiteralOperand(sentinel);
                EmitBitMatchHeader(
                    0,
                    compare,
                    2,
                    0,
                    null
                );
                owner.MoveToX0(XRegisterTag, 1);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entries[(function.Name, 1)]), 1, null);
                Mark(compare);
                EmitBitMatchHeader(
                    0,
                    reject,
                    2,
                    0,
                    null
                );
                owner.instructions.WriteByte(SelectValue);
                KindOperand();
                owner.Operand(LabelTag, reject);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, accepted.Count * 2);
                foreach (int key in accepted)
                {
                    owner.LiteralOperand(Term.I(key));
                    owner.Operand(LabelTag, selected);
                }

                Mark(selected);
                EmitStateByteSize(
                    measure,
                    1,
                    3,
                    0
                );
                owner.Op(IsGreaterOrEqual, LabelTag, within);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    MaximumBitSize
                );
                owner.LiteralOperand(Term.I((long)limit.Value + 1));
                EmitOwnedRecordHeap(3 + failure.Items.Count + 1, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(error);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, failure.Items.Count);
                foreach (var value in fields)
                {
                    owner.LiteralOperand(value);
                }

                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
                Mark(within);
                EmitOwnedRecordHeap(success.Items.Count + 1, 3);
                owner.EmitTupleHeader(XRegisterTag, success.Items.Count);
                foreach (var value in success.Items)
                {
                    if (value is Expr.Variable variable)
                    {
                        owner.Operand(XRegisterTag, variable.Name == kind.Name ? 2 : 1);
                    }
                    else
                    {
                        TryFoldSourceConstant(value, out var literal);
                        owner.LiteralOperand(literal);
                    }
                }

                owner.instructions.WriteByte(Return);
                Mark(reject);
                owner.EmitLiteralReturn(rejected);
            }

            void KindOperand() => owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                byte.MaxValue
            );

            static Expr Expand(Expr result) =>
                result is Expr.RecordConstruction record ? RecordExpressions.Create(record) : result;

            static bool IsPrefix(BitSegment segment, string name) =>
                segment is { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: Expr.Variable operand }
                    && operand.Name == name;

            static bool IsByte(BitSegment segment) =>
                segment is { Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit, Signed: false }
                    && FixedSize(segment) == BitSyntaxDefaults.BinaryUnit;

            bool ReadTests(Expr test)
            {
                if (test is Expr.Binary { Operator: ErlangOperators.OrElse } alternatives)
                {
                    return ReadTests(alternatives.Left) && ReadTests(alternatives.Right);
                }

                return test is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual,
                    Left: Expr.Variable variable, Right: Expr.Literal { Value: Integer value }
                }
                    && variable.Name == kind.Name && value.Value >= 0 && value.Value <= byte.MaxValue
                    && accepted.Add((int)value.Value);
            }
        }

        private List<BinaryConstructionSegment> ReadBinaryConstruction(Expr.Bits bits)
        {
            var segments = new List<BinaryConstructionSegment>();
            bool optimize = owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled;
            for (int index = 0; index < bits.Segments.Count; index++)
            {
                BitSegment segment = bits.Segments[index];
                Term encoded = Nil.Value;
                bool constant = segment.Endian != BitByteOrders.Native
                    && AttributeLiteral.TryNormalizeConstant(new Expr.Bits([segment]), out encoded)
                    && encoded is BitString;
                if (constant && encoded is BitString bytes
                    && (bytes.IsBinary || optimize && bytes.BitLength < WideIntegerSignFillBits))
                {
                    if (optimize && bytes.IsBinary
                        && TryLowerWideBigEndianInteger(
                            segment,
                            bytes,
                            index + 1,
                            segments
                        ))
                    {
                        continue;
                    }

                    if (bytes.BitLength != 0)
                    {
                        segments.Add(new(
                            BinaryStringSegment,
                            0,
                            BitSyntaxDefaults.BinaryUnit,
                            BitByteOrders.Big,
                            segment.Value,
                            new Expr.Literal(Term.I(bytes.BitLength / BitSyntaxDefaults.BinaryUnit)),
                            bytes.ToArray(),
                            bytes.IsBinary ? null : bytes.BitLength
                        ));
                    }
                    continue;
                }
                if (segment.IsStringLiteral)
                {
                    throw new NotSupportedException(Unsupported);
                }

                bool unicode = BitUnicode.IsUtf(segment.Type);
                Expr size = segment.Size ?? new Expr.Literal(segment.Type switch
                {
                    BitSegmentTypes.Integer => Term.I(BitSyntaxDefaults.IntegerWidth),
                    BitSegmentTypes.Float => Term.I(BitSyntaxDefaults.FloatWidth),
                    BitSegmentTypes.Binary => Term.A(BitSizeAtoms.All),
                    _ => Term.A(CommonAtomNames.Undefined)
                });
                string kind = index == 0 && segment.Type == BitSegmentTypes.Binary
                    && size is Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } } && !constant
                    ? BinaryAppendSegment
                    : segment.Type;
                segments.Add(new(
                    kind,
                    constant ? 0 : index + 1,
                    unicode ? 0 : segment.Unit,
                    segment.Endian,
                    segment.Value,
                    size,
                    null
                ));
            }

            segments = PackPartialBinaryStrings(segments);
            CoalesceBinaryConstructionStrings(segments);

            return segments;
        }

        private static bool TryLowerWideBigEndianInteger(
            BitSegment segment,
            BitString encoded,
            int number,
            List<BinaryConstructionSegment> segments
        )
        {
            if (segment is not { Type: BitSegmentTypes.Integer, Endian: BitByteOrders.Big }
                || encoded.BitLength is < WideIntegerSignFillBits or > MaximumOptimizedIntegerBits
                || !AttributeLiteral.TryNormalizeConstant(segment.Value, out Term value)
                || value is not Integer integer)
            {
                return false;
            }

            // OTP rounds the significant magnitude up to a whole byte before
            // splitting off a sufficiently long sign-filled prefix.
            BigInteger significant = integer.Value.Sign < 0 ? ~integer.Value : integer.Value;
            long bits = significant.GetBitLength();
            long suffixWidth = (bits + BitSyntaxDefaults.BinaryUnit - 1)
                / BitSyntaxDefaults.BinaryUnit * BitSyntaxDefaults.BinaryUnit;
            if (suffixWidth > encoded.BitLength - WideIntegerSignFillBits)
            {
                return false;
            }

            int suffixBits = (int)suffixWidth;
            int prefixBits = encoded.BitLength - suffixBits;
            int unit = suffixBits == 0 ? segment.Unit : BitSyntaxDefaults.BitStringUnit;
            segments.Add(new(
                BitSegmentTypes.Integer,
                number,
                unit,
                BitByteOrders.Big,
                new Expr.Literal(Term.I(integer.Value.Sign < 0 ? -1 : 0)),
                new Expr.Literal(Term.I(prefixBits / unit)),
                null
            ));
            if (suffixBits != 0)
            {
                var suffix = encoded.SliceBits(prefixBits, suffixBits);
                segments.Add(new(
                    BinaryStringSegment,
                    0,
                    BitSyntaxDefaults.BinaryUnit,
                    BitByteOrders.Big,
                    segment.Value,
                    new Expr.Literal(Term.I(suffixBits / BitSyntaxDefaults.BinaryUnit)),
                    suffix.ToArray()
                ));
            }

            return true;
        }

        private static List<BinaryConstructionSegment> PackPartialBinaryStrings(List<BinaryConstructionSegment> segments)
        {
            if (!segments.Any(segment => segment.PartialBitLength.HasValue))
            {
                return segments;
            }

            var result = new List<BinaryConstructionSegment>(segments.Count);
            for (int index = 0; index < segments.Count; index++)
            {
                BinaryConstructionSegment segment = segments[index];
                if (segment.Bytes is null)
                {
                    result.Add(segment);
                    continue;
                }

                int start = index;
                bool containsPartial = segment.PartialBitLength.HasValue;
                while (index + 1 < segments.Count && segments[index + 1].Bytes is not null)
                {
                    index++;
                    containsPartial |= segments[index].PartialBitLength.HasValue;
                }

                if (!containsPartial)
                {
                    result.AddRange(segments.GetRange(start, index - start + 1));
                    continue;
                }

                // The SSA binary-construction pass joins literal bitstrings
                // before the code generator divides each run into bytes and a tail.
                var parts = new (Term, Term?, BitSegment)[index - start + 1];
                for (int item = start; item <= index; item++)
                {
                    BinaryConstructionSegment literal = segments[item];
                    var bits = new BitString(literal.Bytes!, literal.PartialBitLength);
                    parts[item - start] = (bits, null, new(
                        new Expr.Literal(bits),
                        null,
                        BitSegmentTypes.Binary,
                        BitSyntaxDefaults.BitStringUnit
                    ));
                }

                var packed = BitConstruction.Create(parts);
                int trailingBits = packed.BitLength % BitSyntaxDefaults.BinaryUnit;
                int alignedBits = packed.BitLength - trailingBits;
                if (alignedBits != 0)
                {
                    result.Add(segment with
                    {
                        Size = new Expr.Literal(Term.I(alignedBits / BitSyntaxDefaults.BinaryUnit)),
                        Bytes = packed.SliceBits(0, alignedBits).ToArray(),
                        PartialBitLength = null
                    });
                }

                if (trailingBits != 0)
                {
                    byte residue = packed.SliceBits(alignedBits, trailingBits).ToArray()[0];
                    result.Add(new(
                        BitSegmentTypes.Integer,
                        0,
                        BitSyntaxDefaults.BitStringUnit,
                        BitByteOrders.Big,
                        new Expr.Literal(Term.I(residue >> (BitSyntaxDefaults.BinaryUnit - trailingBits))),
                        new Expr.Literal(Term.I(trailingBits)),
                        null
                    ));
                }
            }

            return result;
        }

        private static void CoalesceBinaryConstructionStrings(List<BinaryConstructionSegment> segments)
        {
            int output = 0;
            for (int index = 0; index < segments.Count; index++)
            {
                var segment = segments[index];
                if (segment.Bytes is { } first && index + 1 < segments.Count && segments[index + 1].Bytes is not null)
                {
                    var run = new List<byte>(first);
                    while (index + 1 < segments.Count && segments[index + 1].Bytes is { } next)
                    {
                        run.AddRange(next);
                        index++;
                    }

                    segment = segment with
                    {
                        Bytes = run.ToArray(),
                        Size = new Expr.Literal(Term.I(run.Count))
                    };
                }

                segments[output++] = segment;
            }

            segments.RemoveRange(output, segments.Count - output);
        }

        private void EmitBinaryConstructionHeader(
            Expr.Bits bits,
            List<BinaryConstructionSegment> segments,
            int live,
            int? failure,
            BeamSourceLocation? previousLine = null
        )
        {
            if (failure is null)
            {
                var previous = previousLine ?? location;
                owner.EmitArithmeticLine(bits.SourceLine, ref previous);
            }

            BigInteger unit = BinaryConstructionResultUnit(segments);
            if (segments is [{ Kind: BinaryAppendSegment or BinaryPrivateAppendSegment } append, ..])
            {
                unit = BigInteger.Max(unit, append.Unit);
            }

            owner.BeginBinaryConstruction(
                failure ?? 0,
                live,
                unit,
                0,
                segments.Count
            );
        }

        private static BigInteger BinaryConstructionResultUnit(List<BinaryConstructionSegment> segments)
        {
            const int utf16Unit = UtfSegmentLimits.Utf16BytesPerCharacter * BitSyntaxDefaults.BinaryUnit;
            const int utf32Width = UtfSegmentLimits.Utf32BytesPerScalar * BitSyntaxDefaults.BinaryUnit;
            BigInteger fixedBits = 0;
            BigInteger variableUnit = MaximumBinaryConstructionUnit;
            foreach (var segment in segments)
            {
                switch (segment)
                {
                    case { Kind: BitSegmentTypes.Utf8 }:
                        fixedBits += BitSyntaxDefaults.BinaryUnit;
                        variableUnit = BigInteger.GreatestCommonDivisor(variableUnit, BitSyntaxDefaults.BinaryUnit);
                        break;
                    case { Kind: BitSegmentTypes.Utf16 }:
                        fixedBits += utf16Unit;
                        variableUnit = BigInteger.GreatestCommonDivisor(variableUnit, utf16Unit);
                        break;
                    case { Kind: BitSegmentTypes.Utf32 }:
                        fixedBits += utf32Width;
                        break;
                    case { Size: Expr.Literal { Value: Integer size } } when size.Value >= 0:
                        fixedBits += size.Value * segment.Unit;
                        break;
                    case
                    {
                        Size: Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } },
                        Value: Expr.Literal { Value: BitString bits }
                    }:
                        fixedBits += bits.BitLength;
                        break;
                    default:
                        variableUnit = BigInteger.GreatestCommonDivisor(variableUnit, segment.Unit);
                        break;
                }
            }

            return BigInteger.GreatestCommonDivisor(fixedBits, variableUnit);
        }

        private bool EmitBinaryConstructionSegment(BinaryConstructionSegment segment)
        {
            owner.EmitBinarySegmentPrefix(
                segment.Kind,
                segment.Number,
                segment.Unit,
                segment.Endian
            );
            if (segment.Bytes is not { } bytes)
            {
                return false;
            }

            owner.Operand(BeamWire.UnsignedTag, owner.InternBinaryString(bytes));
            owner.LiteralOperand(((Expr.Literal)segment.Size).Value);

            return true;
        }
    }
}
