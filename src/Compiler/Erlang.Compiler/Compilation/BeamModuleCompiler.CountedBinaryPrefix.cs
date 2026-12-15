using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LengthHeader(
            Erlang.Pattern.Variable Input,
            Erlang.Pattern.Variable Length,
            BitSegment Size,
            int LengthBits,
            long Minimum,
            long Maximum,
            int PrefixBits,
            long Prefix,
            int Skipped
        )
        {
            internal int Bits => PrefixBits + Skipped + LengthBits;
        }

        private static LengthHeader? ReadLengthHeader(Clause row)
        {
            if (row.Patterns[0] is not AliasPattern alias
                || !TryReadPatternAlias(alias, out var input, out var shape)
                || shape is not BitPattern { Segments: [.., var size, var rest] } bits
                || size.Value is not Erlang.Pattern.Variable length || !DistinctBindings(input, length)
                || !ReadUnsignedWidth(size.Specification, out int width)
                || ReadBinaryTailBinding(rest) is not { Name: VariableScopeNames.Wildcard }
                || row.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual,
                    Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer minimum }
                }
                || tested.Name != length.Name || minimum.Value < 0 || minimum.Value >= (1L << width))
            {
                return null;
            }

            long prefix = 0;
            int fixedBits = 0;
            int skipped = 0;
            foreach (var part in bits.Segments.Take(bits.Segments.Count - 2))
            {
                if (part.Specification is not
                    {
                        Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit,
                        Endian: BitByteOrders.Big, Signed: false, IsStringLiteral: false
                    }
                    || FixedSize(part.Specification) is not int count || count <= 0
                    || count > sizeof(long) * ByteMatrixWidth - fixedBits - skipped)
                {
                    return null;
                }

                if (IsEffectWildcard(part.Value))
                {
                    skipped += count;
                }
                else if (skipped == 0 && fixedBits + count < sizeof(long) * ByteMatrixWidth
                    && part.Value is Erlang.Pattern.Literal { Value: Integer key } && key.Value >= 0 && key.Value < (1L << count))
                {
                    prefix = (prefix << count) | (long)key.Value;
                    fixedBits += count;
                }
                else
                {
                    return null;
                }
            }

            return new LengthHeader(
                input,
                length,
                size.Specification,
                width,
                (long)minimum.Value,
                (1L << width) - 1,
                fixedBits,
                prefix,
                skipped
            );
        }

        // Only real incoming calls establish the initial argument types.
        // A recursive tail preserves byte alignment and integer subtraction.
        private bool HasAlignedLengthInputs(FunctionDefinition function, Expr.Call recurse, Atom unlimited)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                2,
                (_, call) =>
            {
                if (ReferenceEquals(call, recurse))
                {
                    return true;
                }

                if (call.Arguments is not [Expr.Call bytes, Expr.Call limit] || !HasOrdinaryClosedTryTarget(bytes)
                    || !HasOrdinaryClosedTryTarget(limit)
                    || !localFunctions.TryGetValue((bytes.Function, bytes.Arguments.Count), out var producer)
                    || !localFunctions.TryGetValue((limit.Function, limit.Arguments.Count), out var selector)
                    || !CanEmitClosedTryTuple(producer) || !CanEmitClosedTryTuple(selector)
                    || !producer.Clauses.All(BinaryOrAtom) || !selector.Clauses.All(IntegerOrSentinel))
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            ) && seeded;

            static bool BinaryOrAtom(Clause row)
            {
                if (row.Body is Expr.Literal { Value: Atom })
                {
                    return true;
                }

                return row.Body is Expr.Variable value && row.Patterns is [BitPattern { Segments: [.., var last] }]
                    && ReadBinaryTailBinding(last) is { } bound && value.Name == bound.Name;
            }

            bool IntegerOrSentinel(Clause row)
            {
                if (row.Body is Expr.Literal { Value: Atom atom })
                {
                    return atom.Equals(unlimited);
                }

                Expr? guard = row.Guard;
                while (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    guard = both.Left;
                }

                return row.Body is Expr.Variable result && guard is Expr.Call
                {
                    Function: AutoImportNames.IsInteger,
                    Arguments: [Expr.Variable tested], DynamicRemote: false
                } check
                    && result.Name == tested.Name && owner.ResolvesErlangBif(check);
            }
        }

        private bool TryEmitAlignedLengthScan(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity != 2 || function.Clauses is not [
                { Guard: null, Patterns: [var ignored, Erlang.Pattern.Literal { Value: Integer stop }], Body: Expr.Literal terminal },
                    var accepted, var skipped,
                { Guard: null, Patterns: [var any, var other], Body: Expr.Literal fallback }]
                || !IsEffectWildcard(ignored) || !IsEffectWildcard(any) || !IsEffectWildcard(other)
                || !IsEffectWildcard(accepted.Patterns[1]) || !terminal.Value.Equals(fallback.Value)
                || ReadLengthHeader(accepted) is not { } hit || ReadLengthHeader(skipped) is not { } miss
                || hit.PrefixBits <= ByteMatrixWidth || miss.PrefixBits != 0 || hit.Bits % ByteMatrixWidth != 0
                || miss.Bits != hit.Bits || hit.Skipped == 0 || miss.Bits % ByteMatrixWidth != 0
                || skipped.Patterns[1] is not Erlang.Pattern.Variable count
                || accepted.Body is not Expr.Case
                {
                    Value: Expr.Variable packet, Clauses: [
                    {
                        Guard: null, Patterns: [BitPattern { Segments: [var slice, var unused] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Value: Expr.Variable input, Pattern: BitPattern { Segments: [var header, var payload] } } match,
                            Expr.Call { Arguments: [Expr.Variable data] } consume
                        ]
                        }
                    },
                    var noSlice]
                }
                || packet.Name != hit.Input.Name || !IsSizedCursorSegment(slice, BitSegmentTypes.Binary, hit.Length.Name)
                || slice.Value is not Erlang.Pattern.Variable chunk || input.Name != chunk.Name
                || ReadBinaryTailBinding(unused) is not { Name: VariableScopeNames.Wildcard }
                || !IsEffectWildcard(header.Value) || !IsByteString(header.Specification)
                || FixedSize(header.Specification) is not int bytes || bytes <= 0
                || ReadBinaryTailBinding(payload) is not { } result || result.Name != data.Name
                || !DistinctBindings(
                    hit.Input,
                    hit.Length,
                    chunk,
                    result
                ) || !HasOrdinaryClosedTryTarget(consume)
                || !IsMiss(noSlice, terminal.Value)
                || skipped.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable padding, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Remainder, Right: Expr.Literal { Value: Integer divisor },
                            Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Literal { Value: Integer span },
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Remainder, Left: Expr.Variable size,
                                    Right: Expr.Literal { Value: Integer modulo }
                                } rem
                            }
                        }
                    },
                    Expr.Case
                    {
                        Value: Expr.Variable original, Clauses: [
                        {
                            Guard: null, Patterns: [BitPattern { Segments: [var first, var second, var suffix] }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable next, Expr.If
                                {
                                    Clauses: [
                                    {
                                        Guard: Expr.Binary
                                        {
                                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                            Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom sentinel }
                                        }, Body: Expr.Variable unchanged
                                    },
                                    {
                                        Guard: var always, Body: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus, Left: Expr.Variable remaining,
                                            Right: Expr.Literal { Value: Integer amount }
                                        } decrease
                                    }
                            ]
                                }]
                            } recur
                        },
                        var noRest]
                    }
                ]
                }
                || !divisor.Equals(span) || !divisor.Equals(modulo) || divisor.Value < 2 || divisor.Value > int.MaxValue
                || size.Name != miss.Length.Name || original.Name != miss.Input.Name
                || !IsEffectWildcard(first.Value) || !IsEffectWildcard(second.Value)
                || !IsSizedCursorSegment(first, BitSegmentTypes.Binary, miss.Length.Name)
                || !IsSizedCursorSegment(second, BitSegmentTypes.Binary, padding.Name)
                || ReadBinaryTailBinding(suffix) is not { } rest || next.Name != rest.Name
                || !DistinctBindings(
                    miss.Input,
                    miss.Length,
                    count,
                    padding,
                    rest
                )
                || !IsDefaultGuard(always) || tested.Name != count.Name || unchanged.Name != count.Name
                || remaining.Name != count.Name || recur.Function != function.Name || !IsMiss(noRest, terminal.Value)
                || !HasAlignedLengthInputs(function, recur, sentinel))
            {
                return false;
            }

            int retry = Label();
            int loop = Label();
            int end = Label();
            int failure = Label();
            int alignment = (int)divisor.Value;
            owner.Op(ExactNotEqualTest, LabelTag, end);
            owner.EmitTypedRegister(1, AtomTypeBits | IntegerTypeBits);
            owner.LiteralOperand(stop);
            owner.Op(StartBinaryMatch, LabelTag, end);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            SaveScanPosition(0, 2);

            // Factor out one octet before matching the remaining literal bits.
            ReadScanOctet(
                0,
                3,
                retry,
                3
            );
            int residual = hit.PrefixBits - ByteMatrixWidth;
            EmitScanKey(3, (byte)(hit.Prefix >> residual), retry);
            MatchLength(hit, residual, retry);
            RestoreInput();
            owner.Op(GetBinarySegment, LabelTag, end);
            owner.EmitMatchContext(0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            SizeOperands(hit);
            owner.Operand(XRegisterTag, 0);
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBitMatchHeader(
                1,
                failure,
                9,
                bytes * ByteMatrixWidth,
                BitSyntaxDefaults.BitStringUnit
            );
            EmitBinaryPrefixSkip(bytes * ByteMatrixWidth);
            EmitByteTailOperands(2, 0, BitSyntaxDefaults.BitStringUnit);
            EmitPreparedTail(consume, location);

            // Retry only on a header or guard miss. A failure inside the case
            // expression has already committed to that clause.
            Mark(retry);
            RestoreInput();
            MatchLength(miss, 0, end);
            var at = location;
            owner.EmitArithmeticLine(rem.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Remainder, 4);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                miss.Minimum,
                miss.Maximum
            );
            owner.LiteralOperand(divisor);
            owner.Operand(XRegisterTag, 4);
            EmitCheckedArithmetic(ErlangOperators.Minus, 5);
            owner.LiteralOperand(span);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                alignment - 1
            );
            owner.Operand(XRegisterTag, 4);
            EmitCheckedArithmetic(ErlangOperators.Remainder, 5);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                1,
                alignment
            );
            owner.LiteralOperand(modulo);
            owner.Operand(XRegisterTag, 4);
            RestoreInput();
            owner.Op(SkipBinaryBits, LabelTag, end);
            owner.EmitMatchContext(0);
            SizeOperands(miss);
            owner.Op(SkipBinaryBits, LabelTag, end);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                alignment - 1
            );
            owner.Operand(BeamWire.UnsignedTag, ByteMatrixWidth);
            owner.Operand(BeamWire.UnsignedTag, 0);
            EmitScanSuffix(
                0,
                0,
                2,
                XRegisterTag
            );
            owner.Op(ExactNotEqualTest, LabelTag, loop);
            owner.EmitTypedRegister(1, AtomTypeBits | IntegerTypeBits);
            owner.LiteralOperand(sentinel);
            owner.EmitArithmeticLine(decrease.SourceLine, ref at);
            EmitCheckedArithmetic(ErlangOperators.Minus, 2);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(amount);
            owner.Operand(XRegisterTag, 1);
            Mark(loop);
            EmitPreparedTail(recur, at);

            Mark(end);
            owner.EmitConstant(terminal.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            static bool IsMiss(Clause row, Term value) =>
                row is { Guard: null, Patterns: [var ignore], Body: Expr.Literal literal }
                && IsEffectWildcard(ignore) && value.Equals(literal.Value);

            void RestoreInput()
            {
                owner.Op(SetBinaryPosition, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
            }

            void SizeOperands(LengthHeader plan)
            {
                owner.EmitTypedRegister(
                    3,
                    IntegerTypeBits,
                    plan.Minimum,
                    plan.Maximum
                );
                owner.Operand(BeamWire.UnsignedTag, ByteMatrixWidth);
                owner.Operand(BeamWire.UnsignedTag, 0);
            }

            void MatchLength(LengthHeader plan, int compare, int onMiss)
            {
                const int ensureOperands = 3;
                const int equalityOperands = 4;
                const int skipOperands = 2;
                const int integerOperands = 6;
                int comparisons = (compare + MaximumEqualityCommandBits - 1) / MaximumEqualityCommandBits;
                EmitBitMatchHeader(
                    0,
                    onMiss,
                    ensureOperands + comparisons * equalityOperands + skipOperands + integerOperands,
                    compare + plan.Skipped + plan.LengthBits,
                    compare == 0 ? BitSyntaxDefaults.BitStringUnit : ByteMatrixWidth
                );
                EmitFixedBitEquality(compare, plan.Prefix);
                EmitBinaryPrefixSkip(plan.Skipped);
                EmitBitSegment(
                    plan.Size,
                    plan.LengthBits,
                    3,
                    XRegisterTag,
                    3
                );
                owner.Op(IsGreaterOrEqual, LabelTag, onMiss);
                owner.EmitTypedRegister(
                    3,
                    IntegerTypeBits,
                    0,
                    plan.Maximum
                );
                owner.LiteralOperand(Term.I(plan.Minimum));
            }
        }

        private bool TryEmitCountedBinaryPrefix(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || function.Arity != 2 || owner.OnLoadFunction is not null
                || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [BitPattern { Segments.Count: 0 }, Pattern.Variable emptyCount],
                    Body: Expr.Variable value
                },
                {
                    Guard: null, Patterns: [BitPattern { Segments: [var stopByte, var ignoredTail] }, Pattern.Variable stopCount],
                    Body: var stop
                },
                {
                    Guard: null, Patterns: [BitPattern { Segments: [var octet, var tail] }, Pattern.Variable count],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next, _] } recur
                }
                ]
                || emptyCount.Name == VariableScopeNames.Wildcard || value.Name != emptyCount.Name
                || stopByte.Value is not Pattern.Literal { Value: Integer key }
                || !IsUnsignedByte(stopByte.Specification) || key.Value < byte.MinValue || key.Value > byte.MaxValue
                || ReadBinaryTailBinding(ignoredTail) is not { } ignored
                || ignored.Name != VariableScopeNames.Wildcard && ignored.Name == stopCount.Name
                || octet.Value is not Pattern.Variable octetBinding || !IsUnsignedByte(octet.Specification)
                || ReadBinaryTailBinding(tail) is not { } rest || rest.Name != next.Name || next.Name == VariableScopeNames.Wildcard
                || !DistinctBindings(rest, count)
                || octetBinding.Name != VariableScopeNames.Wildcard && !DistinctBindings(octetBinding, rest, count)
                || ReadScannerAdvance(
                    function,
                    recur,
                    rest.Name,
                    count.Name
                ) is not { } advance
                || advance.Right is not Expr.Literal { Value: Integer increment } || !increment.Value.IsOne
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            bool returnsCount = stop is Expr.Variable selected && selected.Name == stopCount.Name
                && selected.Name != VariableScopeNames.Wildcard;
            EntryCall? tailThrow = null;
            if (!returnsCount)
            {
                if (stop is not Expr.Call raise || ReadStackFreeThrow(raise) is not { } stackFree
                    || stackFree.Arguments.Any(argument => !AttributeLiteral.TryNormalizeConstant(argument, out _))
                    || ReadEntryCall(raise, [], allowControlTransfer: true) is not { } ordinaryThrow)
                {
                    return false;
                }

                tailThrow = PrepareStackFreeTailThrow(ordinaryThrow);
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
                {
                    if (ReferenceEquals(call, recur))
                    {
                        return true;
                    }

                    if (call.Arguments[1] is not Expr.Literal { Value: Integer seed } || !seed.Value.IsZero)
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) || !seeded || !HasBinaryLocalArgument(function, recur, trackGuardedBinaryInputs: true))
            {
                return false;
            }

            int mismatch = owner.nextLabel - 2;
            int readByte = Label();
            int continueCounting = Label();
            int restore = Label();
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetBinaryPosition, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitBitMatchHeader(
                0,
                readByte,
                2,
                0,
                tailUnit: null
            );
            EmitCount();

            Mark(readByte);
            EmitBitMatchHeader(
                0,
                restore,
                9,
                BitSyntaxDefaults.BinaryUnit,
                BitSyntaxDefaults.BitStringUnit
            );
            EmitBitSegment(
                octet.Specification,
                BitSyntaxDefaults.BinaryUnit,
                2,
                XRegisterTag,
                2
            );
            owner.Op(ExactEqualTest, LabelTag, continueCounting);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                byte.MinValue,
                byte.MaxValue
            );
            owner.LiteralOperand(key);
            if (returnsCount)
            {
                EmitCount();
            }
            else
            {
                EmitRegisterTailCall(tailThrow!);
            }

            Mark(continueCounting);
            BeamSourceLocation previous = location;
            owner.EmitArithmeticLine(advance.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2));
            owner.EmitTypedRegister(1, IntegerTypeBits, 0);
            owner.LiteralOperand(increment);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);

            Mark(restore);
            owner.Op(SetBinaryPosition, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Op(GetBinaryTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Op(Jump, LabelTag, mismatch);

            return true;

            void EmitCount()
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
