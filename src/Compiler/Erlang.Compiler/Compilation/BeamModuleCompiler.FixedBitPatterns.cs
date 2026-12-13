using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool IsByteString(BitSegment segment) =>
            segment is { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, IsStringLiteral: false };

        private bool TryEmitIndexedByte(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable binary, Pattern.Variable index],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Pattern.Variable offset,
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.ShiftRight, Left: Expr.Variable position, Right: Expr.Literal scale
                                } address
                            },
                        Expr.Match
                            {
                                Pattern: Pattern.Variable shift,
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Literal high,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable other, Right: Expr.Literal mask
                                    } limit
                                } distance
                            },
                        Expr.Match
                            {
                                Value: Expr.Variable input, Pattern: BitPattern
                                {
                                    Segments: [
                                    { Value: Pattern.Variable prefix, Specification: { Size: Expr.Variable length } front },
                                    { Value: Pattern.Variable value, Specification: var field },
                                    { Value: Pattern.Variable suffix, Specification: { Size: null } tail }]
                                }
                            } match,
                        var result]
                        }
                    }]
                || !DistinctBindings(
                    binary,
                    index,
                    offset,
                    shift,
                    value
                )
                || input.Name != binary.Name || length.Name != offset.Name || position.Name != index.Name || other.Name != index.Name
                || scale.Value is not Integer || !mask.Value.Equals(high.Value)
                || !high.Value.Equals(Term.I(BitSyntaxDefaults.BinaryUnit - 1))
                || !IsByteString(front) || !IsByteString(tail) || !IsUnsignedByte(field))
            {
                return false;
            }

            // A value is needed for each side of the split only when rebuilding the binary.
            // In either case retain the original term until the combined width and unit check.
            bool update = result is Expr.Bits;
            Expr.Binary operation;
            Expr.Binary combine;
            Expr.Literal bit;
            Expr.Literal? expected = null;
            if (result is Expr.Bits
                {
                    Segments: [
                    { Size: null, Value: Expr.Variable start } before,
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.BitwiseOr, Left: Expr.Variable data,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.ShiftLeft, Left: Expr.Literal one, Right: Expr.Variable amount
                            } set
                        } merge
                    } middle,
                    { Size: null, Value: Expr.Variable end } after]
                }
                && DistinctBindings(
                    binary,
                    index,
                    offset,
                    shift,
                    prefix,
                    value,
                    suffix
                )
                && IsByteString(before) && IsByteString(after) && IsUnsignedByte(middle)
                && start.Name == prefix.Name && end.Name == suffix.Name && data.Name == value.Name
                && amount.Name == shift.Name && one.Value.Equals(Term.I(1)))
            {
                operation = set;
                combine = merge;
                bit = one;
            }
            else if (result is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual, Right: Expr.Literal comparison,
                Left: Expr.Binary
                {
                    Operator: ErlangOperators.BitwiseAnd, Right: Expr.Literal low,
                    Left: Expr.Binary
                    {
                        Operator: ErlangOperators.ShiftRight, Left: Expr.Variable extracted, Right: Expr.Variable count
                    } read
                } test
            }
                && IsWildcard(prefix) && IsWildcard(suffix) && extracted.Name == value.Name
                && count.Name == shift.Name && low.Value.Equals(Term.I(1)))
            {
                operation = read;
                combine = test;
                bit = low;
                expected = comparison;
            }
            else
            {
                return false;
            }

            const int width = BitSyntaxDefaults.BinaryUnit;
            const int highestBit = width - 1;
            var at = location;
            owner.EmitArithmeticLine(address.SourceLine, ref at);
            EmitCheckedArithmetic(address.Operator, 2);
            if (owner.ReadResultAlternatives()?.ProvesInteger((function.Name, function.Arity), 1) == true)
            {
                owner.EmitTypedRegister(1, IntegerTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }

            owner.LiteralOperand(scale.Value);
            owner.Operand(XRegisterTag, 2);
            owner.EmitArithmeticLine(limit.SourceLine, ref at);
            EmitCheckedArithmetic(limit.Operator, 3);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(mask.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitArithmeticLine(distance.SourceLine, ref at);
            EmitCheckedArithmetic(distance.Operator, 3);
            owner.LiteralOperand(high.Value);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                highestBit
            );
            owner.Operand(XRegisterTag, 1);

            int failed = Label();
            owner.Op(StartBinaryMatch, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 3);
            owner.Op(update ? GetBinarySegment : SkipBinaryBits, LabelTag, failed);
            if (update)
            {
                owner.EmitMatchContext(3);
                owner.Operand(BeamWire.UnsignedTag, 4);
            }
            else
            {
                owner.Operand(XRegisterTag, 3);
            }

            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.Operand(BeamWire.UnsignedTag, 0);
            if (update)
            {
                owner.Operand(XRegisterTag, 2);
            }

            const int ensureOperands = 3;
            const int integerOperands = 6;
            const int tailOperands = 4;
            EmitBitMatchHeader(
                3,
                failed,
                ensureOperands + integerOperands + (update ? tailOperands : 0),
                width,
                width
            );
            EmitBitSegment(
                field,
                width,
                4,
                XRegisterTag,
                0
            );
            if (update)
            {
                owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.Operand(XRegisterTag, 3);
            }

            owner.EmitArithmeticLine(operation.SourceLine, ref at);
            EmitCheckedArithmetic(operation.Operator, update ? 4 : 2);
            if (update)
            {
                owner.LiteralOperand(bit.Value);
            }
            else
            {
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    byte.MaxValue
                );
            }

            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                highestBit
            );
            owner.Operand(XRegisterTag, update ? 1 : 0);
            owner.EmitArithmeticLine(combine.SourceLine, ref at);
            EmitCheckedArithmetic(combine.Operator, update ? 4 : 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                byte.MaxValue
            );
            if (update)
            {
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    1,
                    1 << highestBit
                );
                owner.Operand(XRegisterTag, 0);
                owner.BeginBinaryConstruction(
                    0,
                    4,
                    width,
                    0,
                    3
                );
                owner.EmitBinarySegmentPrefix(
                    BinaryAppendSegment,
                    1,
                    width,
                    BitByteOrders.Big
                );
                owner.EmitTypedRegister(2, MatchableTypeBits, unit: width);
                owner.LiteralOperand(Term.A(BitSizeAtoms.All));
                owner.EmitBinarySegmentPrefix(
                    field.Type,
                    2,
                    field.Unit,
                    field.Endian
                );
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    1,
                    byte.MaxValue
                );
                owner.LiteralOperand(Term.I(width));
                owner.EmitBinarySegmentPrefix(
                    tail.Type,
                    3,
                    width,
                    tail.Endian
                );
                owner.EmitTypedRegister(3, MatchableTypeBits, unit: width);
                owner.LiteralOperand(Term.A(BitSizeAtoms.All));
            }
            else
            {
                owner.LiteralOperand(bit.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    1
                );
                owner.LiteralOperand(expected!.Value);
                owner.Operand(XRegisterTag, 0);
            }

            owner.instructions.WriteByte(Return);
            Mark(failed);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private const string EnsureExactly = "ensure_exactly";
        private const string EnsureAtLeast = "ensure_at_least";
        private const string SkipBits = "skip";
        private const string ReadBinaryTail = "get_tail";
        private const int MaximumEqualityCommandBits = 31;
        private const string SignedBits = "signed";

        private bool TryEmitDirectFixedBitPattern(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [BitPattern { Segments: [var segment] }], Body: Expr.Variable result },
                { Guard: null, Patterns: [Pattern.Variable { }], Body: Expr.Literal fallback }
            ] || segment.Value is not Pattern.Variable binding || binding.Name != result.Name
                || segment.Specification.Type != BitSegmentTypes.Integer || IsByte(segment.Specification)
                || FixedSize(segment.Specification) is not int size)
            {
                return false;
            }

            int failure = Label();
            EmitBitMatchStart(0, failure);
            EmitBitMatchHeader(
                0,
                failure,
                8,
                size * segment.Specification.Unit,
                null
            );
            EmitBitSegment(
                segment.Specification,
                size,
                1,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(fallback.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitRegisterBinaryRebuild(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Body: Expr.Bits bits } clause]
                || clause.Patterns.OfType<BitPattern>().ToArray() is not [var pattern]
                || pattern.Segments.Count < 2
                || pattern.Segments[^1] is not
                {
                    Value: Pattern.Variable { Name: not VariableScopeNames.Wildcard } tail,
                    Specification: { Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit }
                }
                || AttributeLiteral.TryNormalizeConstant(bits, out _))
            {
                return false;
            }

            int source = -1;
            int context = function.Arity;
            int live = context + 1;
            var registers = new Dictionary<string, (int Register, bool Binary)>(StringComparer.Ordinal);
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                switch (clause.Patterns[index])
                {
                    case BitPattern:
                        source = index;
                        break;
                    case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        break;
                    case Pattern.Variable variable when registers.TryAdd(variable.Name, (index, false)):
                        break;
                    default:
                        return false;
                }
            }

            var prefix = pattern.Segments.Take(pattern.Segments.Count - 1).ToArray();
            var sizes = new int[prefix.Length];
            int width = 0;
            int operands = 7; // ensure_at_least and get_tail
            bool captured = false;
            for (int index = 0; index < prefix.Length; index++)
            {
                var (value, spec) = prefix[index];
                if (FixedSize(spec) is not int size || spec.Signed || spec.Endian != BitByteOrders.Big
                    || spec.Type == BitSegmentTypes.Binary && spec.Unit != BitSyntaxDefaults.BinaryUnit
                    || width > int.MaxValue - size * spec.Unit)
                {
                    return false;
                }

                width += size * spec.Unit;
                sizes[index] = size;
                if (IsWildcard(value))
                {
                    operands += 2;
                    continue;
                }

                if (captured || value is not Pattern.Variable binding
                    || !registers.TryAdd(binding.Name, (source, spec.Type == BitSegmentTypes.Binary)))
                {
                    return false;
                }

                captured = true;
                operands += 6;
            }

            if (live >= FirstReservedXRegister || width % BitSyntaxDefaults.BinaryUnit != 0
                || !registers.TryAdd(tail.Name, (context, true))
                || !bits.Segments.All(segment => IsRebuildOperand(segment.Value)
                    && (segment.Size is null || IsRebuildOperand(segment.Size))))
            {
                return false;
            }

            var construction = ReadBinaryConstruction(bits);
            int functionInfo = owner.nextLabel - 2;
            int restore = Label();
            owner.Op(StartBinaryMatch, LabelTag, functionInfo);
            owner.Operand(XRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, context);
            owner.Operand(XRegisterTag, context);
            owner.Op(GetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, live);
            EmitBitMatchHeader(
                context,
                restore,
                operands,
                width,
                BitSyntaxDefaults.BinaryUnit
            );
            for (int index = 0; index < prefix.Length; index++)
            {
                var (value, spec) = prefix[index];
                if (IsWildcard(value))
                {
                    owner.Operand(AtomTag, owner.Intern(SkipBits));
                    owner.Operand(BeamWire.UnsignedTag, sizes[index] * spec.Unit);
                }
                else
                {
                    EmitBitSegment(
                        spec,
                        sizes[index],
                        live,
                        XRegisterTag,
                        source
                    );
                }
            }

            owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(XRegisterTag, context);
            EmitBinaryConstructionHeader(
                bits,
                construction,
                live,
                failure: null
            );
            foreach (var segment in construction)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    EmitRebuildOperand(segment.Value);
                    EmitRebuildOperand(segment.Size);
                }
            }

            owner.instructions.WriteByte(Return);
            Mark(restore);
            owner.Op(SetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, source);
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(XRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Op(Jump, LabelTag, functionInfo);

            return true;

            bool IsRebuildOperand(Expr expression) => expression is Expr.Variable variable
                ? registers.ContainsKey(variable.Name)
                : expression is Expr.Literal;

            void EmitRebuildOperand(Expr expression)
            {
                if (expression is Expr.Variable variable)
                {
                    var (register, binary) = registers[variable.Name];
                    if (binary)
                    {
                        owner.EmitTypedRegister(register, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, register);
                    }
                }
                else
                {
                    owner.LiteralOperand(((Expr.Literal)expression).Value);
                }
            }
        }

        private bool TryEmitBinaryTailRecursion(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [BitPattern { Segments: [var first, var tail] }],
                    Guard: { } guard,
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable remaining] } call
                },
                { Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Variable returned }
                ]
                || call.Function != function.Name || input.Name != returned.Name
                || first.Value is not Pattern.Variable head || head.Name == VariableScopeNames.Wildcard
                || !IsByte(first.Specification)
                || tail.Value is not Pattern.Variable rest || rest.Name != remaining.Name || rest.Name == head.Name
                || rest.Name == VariableScopeNames.Wildcard
                || tail.Specification is not { Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit }
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            IReadOnlyList<Expr> alternatives = guard is Expr.GuardAlternatives disjunction ? disjunction.Items : [guard];
            var keys = new SortedSet<int>();
            foreach (Expr alternative in alternatives)
            {
                if (alternative is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                        Left: Expr.Variable selected,
                        Right: Expr.Literal { Value: Integer key }
                    }
                    || selected.Name != head.Name || key.Value < byte.MinValue || key.Value > byte.MaxValue)
                {
                    return false;
                }

                keys.Add((int)key.Value);
            }

            if (keys.Count < 2)
            {
                return false;
            }

            bool knownBinary = HasBinaryLocalArgument(function, call);
            int context = knownBinary ? 0 : 1;
            int position = 1 - context;
            int live = context + 1;
            int repeat = Label();
            int restore = Label();
            int nonbinary = 0;
            if (knownBinary)
            {
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                nonbinary = Label();
                EmitBitMatchStart(context, nonbinary);
            }

            owner.Op(GetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
            owner.Operand(BeamWire.UnsignedTag, live);
            EmitBitMatchHeader(
                context,
                restore,
                9,
                BitSyntaxDefaults.BinaryUnit,
                knownBinary ? BitSyntaxDefaults.BitStringUnit : BitSyntaxDefaults.BinaryUnit
            );
            EmitBitSegment(
                first.Specification,
                BitSyntaxDefaults.BinaryUnit,
                2,
                XRegisterTag,
                2
            );
            owner.EmitMembershipSelect(
                2,
                restore,
                keys.Select(key => ((Term)Term.I(key), repeat)),
                IntegerTypeBits,
                (byte.MinValue, byte.MaxValue)
            );
            Mark(repeat);
            if (!knownBinary)
            {
                owner.MoveToX0(XRegisterTag, context);
            }

            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            Mark(restore);
            owner.Op(SetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.instructions.WriteByte(Return);
            if (!knownBinary)
            {
                Mark(nonbinary);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool TryEmitFixedBitTuple(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [BitPattern pattern], Body: Expr.Tuple result },
                { Guard: null, Patterns: [Pattern.Variable { }], Body: var fallback }
                ] || !AttributeLiteral.TryNormalizeConstant(fallback, out Term constant))
            {
                return false;
            }

            int width = 0;
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            int nextRegister = 1;
            for (int index = 0; index < pattern.Segments.Count; index++)
            {
                var (value, specification) = pattern.Segments[index];
                bool tail = index == pattern.Segments.Count - 1
                    && specification is { Type: BitSegmentTypes.Binary, Size: null };
                if (!tail)
                {
                    if (FixedSize(specification) is not int size
                        || size * specification.Unit > int.MaxValue - width)
                    {
                        return false;
                    }

                    width += size * specification.Unit;
                    if (ReadFixedBitEquality(pattern.Segments[index], size * specification.Unit) is not null)
                    {
                        continue;
                    }
                }

                if (IsWildcard(value))
                {
                    continue;
                }

                if (value is not Pattern.Variable capture || !registers.TryAdd(capture.Name, tail ? 0 : nextRegister++))
                {
                    return false;
                }
            }

            if (registers.Count == 0 || nextRegister >= FirstReservedXRegister
                || result.Items.Any(item => item is Expr.Variable variable
                    ? !registers.ContainsKey(variable.Name)
                    : !AttributeLiteral.TryNormalizeConstant(item, out _)))
            {
                return false;
            }

            int failure = Label();
            EmitFixedBitPattern(
                pattern,
                0,
                failure,
                registers
            );
            owner.Op(TestHeap, BeamWire.UnsignedTag, result.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, nextRegister);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            foreach (Expr item in result.Items)
            {
                if (item is Expr.Variable variable)
                {
                    owner.Operand(XRegisterTag, registers[variable.Name]);
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(item, out Term literal);
                    owner.LiteralOperand(literal);
                }
            }

            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(constant, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitLongOpenBinaryPrefix(
            BitPattern pattern,
            int value,
            int failure,
            bool knownBinary
        )
        {
            const int maximumEnsuredStringBits = 64;
            int length = pattern.Segments.Count - 1;
            if (length <= maximumEnsuredStringBits / BitSyntaxDefaults.BinaryUnit
                || pattern.Segments[^1] is not
                {
                    Value: Pattern.Variable { Name: VariableScopeNames.Wildcard },
                    Specification:
                    {
                        Type: BitSegmentTypes.Binary, Size: null,
                        Unit: BitSyntaxDefaults.BinaryUnit or BitSyntaxDefaults.BitStringUnit
                    } tail
                })
            {
                return false;
            }

            var prefix = new byte[length];
            for (int index = 0; index < length; index++)
            {
                var segment = pattern.Segments[index];
                if (!IsByte(segment.Specification)
                    || segment.Value is not Pattern.Literal { Value: Integer literal }
                    || literal.Value < byte.MinValue || literal.Value > byte.MaxValue)
                {
                    return false;
                }

                prefix[index] = (byte)literal.Value;
            }

            Load(value);
            const int context = 1;
            EmitBitMatchStart(context, failure, knownBinary);
            owner.EmitBinaryString(prefix, failure, context);
            if (!knownBinary && tail.Unit == BitSyntaxDefaults.BinaryUnit)
            {
                // Matching the constant prefix establishes length. Binary tails
                // still require unit alignment after the last matched byte.
                EmitBitMatchHeader(
                    context,
                    failure,
                    3,
                    0,
                    tail.Unit
                );
            }

            return true;
        }

        private void EmitFixedBitPattern(
            BitPattern pattern,
            int value,
            int failure,
            IReadOnlyDictionary<string, int>? registerCaptures = null,
            bool knownBinary = false,
            int? positionedContext = null,
            int rawEntryLive = 0
        )
        {
            if (positionedContext is null && registerCaptures is null && owner.receiveScratchRegisters is null
                && TryEmitLongOpenBinaryPrefix(
                    pattern,
                    value,
                    failure,
                    knownBinary
                ))
            {
                return;
            }

            for (int index = 0; index < pattern.Segments.Count; index++)
            {
                var segment = pattern.Segments[index].Specification;
                if (FixedSize(segment) is null
                    && !(index == pattern.Segments.Count - 1 && segment is { Type: BitSegmentTypes.Binary, Size: null }))
                {
                    if (positionedContext is not null)
                    {
                        throw new NotSupportedException(Unsupported);
                    }

                    EmitSequentialBitPattern(
                        pattern,
                        value,
                        failure,
                        knownBinary
                    );

                    return;
                }
            }

            int fixedWidth = 0;
            int operandCount = 0;
            int? tailUnit = null;
            var sizes = new List<int>();
            var equalities = new Dictionary<int, (int Width, BigInteger Value, int Count)>();
            for (int index = 0; index < pattern.Segments.Count; index++)
            {
                var segment = pattern.Segments[index];
                BitSegment specification = segment.Specification;
                if (FixedSize(specification) is int size)
                {
                    int width = size * specification.Unit;
                    if (fixedWidth > int.MaxValue - width || tailUnit is not null)
                    {
                        throw new NotSupportedException(Unsupported);
                    }

                    fixedWidth += width;
                    sizes.Add(size);
                    if (ReadFixedBitEquality(segment, width) is { } literal)
                    {
                        int start = index;
                        while (index + 1 < pattern.Segments.Count)
                        {
                            var next = pattern.Segments[index + 1];
                            if (FixedSize(next.Specification) is not int nextSize)
                            {
                                break;
                            }

                            int nextWidth = nextSize * next.Specification.Unit;
                            if (nextWidth > 64 - width || fixedWidth > int.MaxValue - nextWidth
                                || ReadFixedBitEquality(next, nextWidth) is not { } suffix)
                            {
                                break;
                            }

                            literal = (literal << nextWidth) | suffix;
                            width += nextWidth;
                            fixedWidth += nextWidth;
                            sizes.Add(nextSize);
                            index++;
                        }

                        equalities.Add(start, (width, literal, index - start + 1));
                        operandCount += 4 * ((width + MaximumEqualityCommandBits - 1) / MaximumEqualityCommandBits);
                    }
                    else
                    {
                        operandCount += IsWildcard(segment.Value) ? 2 : 6;
                    }
                }
                else if (specification is { Type: BitSegmentTypes.Binary, Size: null }
                    && tailUnit is null)
                {
                    tailUnit = specification.Unit;
                    operandCount += IsWildcard(segment.Value) ? 0 : 4;
                }
                else
                {
                    throw new NotSupportedException(Unsupported);
                }
            }

            if (registerCaptures is null)
            {
                Load(value);
            }

            bool receiving = owner.receiveScratchRegisters is not null;
            int context = receiving || registerCaptures is not null ? 0 : 1;
            if (rawEntryLive == 0)
            {
                EmitBitMatchStart(context, failure, knownBinary);
            }
            else
            {
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
                owner.Operand(BeamWire.UnsignedTag, rawEntryLive);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }

            EmitBitMatchHeader(
                context,
                failure,
                operandCount + (tailUnit is null ? 2 : 3),
                fixedWidth,
                knownBinary && tailUnit == BitSyntaxDefaults.BinaryUnit && fixedWidth % BitSyntaxDefaults.BinaryUnit == 0
                    ? BitSyntaxDefaults.BitStringUnit : tailUnit
            );
            var captures = new List<(Pattern Value, int Slot)>();
            int? receiveTail = null;
            int registerLive = Math.Max(1, rawEntryLive);
            for (int index = 0; index < pattern.Segments.Count; index++)
            {
                var segment = pattern.Segments[index];
                var specification = segment.Specification;
                bool tail = index >= sizes.Count;
                if (IsWildcard(segment.Value))
                {
                    if (!tail)
                    {
                        owner.Operand(AtomTag, owner.Intern(SkipBits));
                        owner.Operand(BeamWire.UnsignedTag, sizes[index] * specification.Unit);
                    }
                    continue;
                }

                if (equalities.TryGetValue(index, out var equality))
                {
                    EmitFixedBitEquality(equality.Width, equality.Value);
                    index += equality.Count - 1;
                    continue;
                }

                int live = owner.receiveScratchRegisters is null ? 2 : ReceiveGuardLiveRegisters;
                int slot = registerCaptures is null ? Slot() : registerCaptures[((Pattern.Variable)segment.Value).Name];
                if (registerCaptures is not null)
                {
                    live = registerLive;
                }

                if (tail)
                {
                    owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
                    owner.Operand(BeamWire.UnsignedTag, live);
                    owner.Operand(BeamWire.UnsignedTag, specification.Unit);
                    owner.Operand(receiving || registerCaptures is not null ? XRegisterTag : YRegisterTag, receiving ? context : slot);
                    if (receiving)
                    {
                        receiveTail = slot;
                    }
                }
                else
                {
                    EmitBitSegment(
                        specification,
                        sizes[index],
                        live,
                        registerCaptures is null ? YRegisterTag : XRegisterTag,
                        slot
                    );
                }

                if (registerCaptures is null)
                {
                    captures.Add((segment.Value, slot));
                }
                else
                {
                    registerLive = Math.Max(registerLive, slot + 1);
                }
            }

            if (receiveTail is int destination)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    context,
                    YRegisterTag,
                    destination
                );
            }

            // A positioned caller passed an open wildcard tail and owns the context only on success.
            if (positionedContext is int contextSlot)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    context,
                    YRegisterTag,
                    contextSlot
                );
            }

            foreach (var capture in captures)
            {
                Pattern(capture.Value, capture.Slot, failure);
            }
        }

        private static BigInteger? ReadFixedBitEquality(BitPatternSegment segment, int width)
        {
            // A literal outside the field's value range cannot match, even if its low bits fit.
            if (segment is not
                {
                    Value: Pattern.Literal { Value: Integer expected },
                    Specification: { Type: BitSegmentTypes.Integer, Endian: BitByteOrders.Big } specification
                }
                || width is <= 0 or > 64)
            {
                return null;
            }

            BigInteger limit = BigInteger.One << (specification.Signed ? width - 1 : width);
            BigInteger minimum = specification.Signed ? -limit : BigInteger.Zero;

            return expected.Value >= minimum && expected.Value < limit
                ? expected.Value & ((BigInteger.One << width) - 1)
                : null;
        }

        private void EmitFixedBitEquality(int width, BigInteger expected)
        {
            while (width > 0)
            {
                int bits = Math.Min(width, MaximumEqualityCommandBits);
                width -= bits;
                BigInteger value = (expected >> width) & ((BigInteger.One << bits) - 1);
                owner.Operand(AtomTag, owner.Intern(ErlangOperators.ExactEqual));
                owner.Operand(AtomTag, NilAtomIndex);
                owner.Operand(BeamWire.UnsignedTag, bits);
                owner.Operand(BeamWire.UnsignedTag, value);
            }
        }

        private static bool IsWildcard(Pattern pattern) =>
            pattern is Pattern.Variable { Name: VariableScopeNames.Wildcard };

        private static int? FixedSize(BitSegment specification)
        {
            if (specification.Type is not (BitSegmentTypes.Integer or BitSegmentTypes.Binary))
            {
                return null;
            }

            if (specification.Size is Expr.Literal { Value: Integer size }
                && size.Value >= 0 && size.Value * specification.Unit <= int.MaxValue)
            {
                return (int)size.Value;
            }

            return specification is { Type: BitSegmentTypes.Integer, Size: null } ? BitSyntaxDefaults.IntegerWidth : null;
        }

        private HashSet<Expr.Match> ReadGuardedBinaryMatches(Expr body, Expr? guard)
        {
            var matches = new HashSet<Expr.Match>(ReferenceEqualityComparer.Instance);
            Visit(body, AddGuardProofs([], guard));

            return matches;

            HashSet<string> AddGuardProofs(HashSet<string> inherited, Expr? condition)
            {
                if (condition is null)
                {
                    return inherited;
                }

                var binaries = new HashSet<string>(inherited, StringComparer.Ordinal);
                foreach (Expr.Call call in PredicateConjuncts(condition).OfType<Expr.Call>())
                {
                    if (call is
                        {
                            Module: null or ErlangModuleNames.Module,
                            DynamicRemote: false,
                            Function: AutoImportNames.IsBinary,
                            Arguments: [Expr.Variable variable]
                        } && owner.ResolvesErlangBif(call))
                    {
                        binaries.Add(variable.Name);
                    }
                }

                return binaries;
            }

            void Visit(Expr expression, HashSet<string> binaries)
            {
                switch (expression)
                {
                    case Expr.Match { Pattern: BitPattern, Value: Expr.Variable input } match
                        when binaries.Contains(input.Name):
                        matches.Add(match);
                        break;
                    case Expr.Sequence sequence:
                        foreach (Expr item in sequence.Items)
                        {
                            Visit(item, binaries);
                        }

                        break;
                    case Expr.Block block:
                        Visit(block.Body, binaries);
                        break;
                    // Case and if do not shadow variables already bound in the enclosing clause.
                    case Expr.Case decision:
                        Visit(decision.Value, binaries);
                        VisitBranches(decision.Clauses, binaries);
                        break;
                    case Expr.If conditional:
                        VisitBranches(conditional.Clauses, binaries);
                        break;
                }
            }

            void VisitBranches(IReadOnlyList<Clause> clauses, HashSet<string> binaries)
            {
                foreach (Clause clause in clauses)
                {
                    Visit(clause.Body, AddGuardProofs(binaries, clause.Guard));
                }
            }
        }

        private void EmitBitMatchStart(int context, int failure, bool knownBinary = false)
        {
            int live = Math.Max(1, ReceiveGuardLiveRegisters);
            if (knownBinary)
            {
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.Op(StartBinaryMatch, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
            }

            owner.Operand(XRegisterTag, context);
        }

        private void EmitBitMatchHeader(
            int context,
            int failure,
            int count,
            int width,
            int? tailUnit
        )
        {
            owner.Op(BinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, context);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, count);
            owner.Operand(AtomTag, owner.Intern(tailUnit is null ? EnsureExactly : EnsureAtLeast));
            owner.Operand(BeamWire.UnsignedTag, width);
            if (tailUnit is int unit)
            {
                owner.Operand(BeamWire.UnsignedTag, unit);
            }
        }

        private void EmitBitSegment(
            BitSegment segment,
            int size,
            int live,
            int destinationTag,
            int destination
        )
        {
            var flags = new List<Term>();
            if (segment.Type == BitSegmentTypes.Integer)
            {
                if (segment.Signed)
                {
                    flags.Add(Term.A(SignedBits));
                }
                if (segment.Endian != BitByteOrders.Big)
                {
                    flags.Add(Term.A(segment.Endian));
                }
            }

            owner.Operand(AtomTag, owner.Intern(segment.Type));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.LiteralOperand(Cons.From(flags));
            owner.Operand(BeamWire.UnsignedTag, size);
            owner.Operand(BeamWire.UnsignedTag, segment.Unit);
            owner.Operand(destinationTag, destination);
        }
    }
}
