using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CursorPrefix(
            EventRecord State,
            int Seed,
            int Flag,
            BitSegment Slice,
            int Width,
            BitSegment Number,
            int Bits,
            BitSegment Selector,
            int Skip,
            Atom Default,
            Integer First,
            Integer Other,
            Integer Expected,
            Integer Threshold,
            Expr.Match Assert,
            Expr.Case Decision,
            Expr.Call Setup,
            Expr.Call Forward
        );

        private static bool HasBinaryRemainder(BitSegment segment) =>
            segment is { Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit };

        private static long UnsignedCeiling(int width) => (1L << width) - 1;

        private CursorPrefix? ReadCursorPrefix(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern input, var state, Erlang.Pattern.Variable option],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable subject, Clauses: [
                        {
                            Patterns: [BitPattern
                            {
                                Segments: [
                                { Value: Erlang.Pattern.Variable number, Specification: var integer },
                                { Value: Erlang.Pattern.Variable selector, Specification: var bit },
                                { Value: var unused, Specification: var skip }, { Value: var suffix, Specification: var rest }]
                            }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual, Left: Expr.Variable tested,
                                Right: Expr.Literal { Value: Atom initial }
                            },
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable asserted, Value: Expr.Literal { Value: Integer expect } } check,
                                    Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [
                                        Expr.Variable original, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable target, Fields: [
                                            { Index: var index, Value: Expr.Variable set }]
                                    } update, Expr.Variable value,
                                        Expr.Variable header, Expr.Variable tail]
                                } setup]
                            }
                        },
                        {
                            Patterns: [BitPattern
                            {
                                Segments: [
                                { Value: Erlang.Pattern.Variable ignored, Specification: var repeated },
                                { Value: Erlang.Pattern.Variable tag, Specification: var flag },
                                { Value: var otherSkip, Specification: var discard }, { Value: var otherSuffix, Specification: var remaining }]
                            }],
                            Guard: Expr.GuardAlternatives
                            {
                                Items: [
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable a, Right: Expr.Literal { Value: Integer first } },
                                    Right: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable b, Right: Expr.Literal { Value: Integer expected } }
                                },
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable c, Right: Expr.Literal { Value: Integer other } },
                                    Right: Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable d, Right: Expr.Literal { Value: Integer threshold } }
                                }]
                            },
                            Body: Expr.Call { Module: null, DynamicRemote: false } forward
                        }]
                    } choice
                }]
                || !TryReadPatternAlias(input, out var packet, out var pattern) || pattern is not BitPattern
                {
                    Segments: [
                    { Value: Erlang.Pattern.Variable prefix, Specification: { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit } slice },
                    { Value: Erlang.Pattern.Variable end, Specification: var final }]
                }
                || ReadEventRecord(state) is not { Alias: { } alias } record || !record.Fields.TryGetValue(tested.Name, out int seed)
                || !record.Fields.TryGetValue(b.Name, out int mode) || b.Name != d.Name || !HasBinaryRemainder(final)
                || FixedSize(slice) is not int length || length <= 0 || !ReadUnsignedWidth(integer, out int width)
                || !ReadUnsignedWidth(repeated, out int again) || width != again || FixedSize(bit) != 1 || FixedSize(flag) != 1
                || bit is not { Type: BitSegmentTypes.Integer, Signed: false, Unit: BitSyntaxDefaults.NumericUnit, Endian: BitByteOrders.Big }
                || flag is not { Type: BitSegmentTypes.Integer, Signed: false, Unit: BitSyntaxDefaults.NumericUnit, Endian: BitByteOrders.Big }
                || FixedSize(skip) is not int count || FixedSize(discard) != count || count <= 0
                || skip.Type != BitSegmentTypes.Integer || discard.Type != BitSegmentTypes.Integer
                || skip.Unit != BitSyntaxDefaults.NumericUnit || discard.Unit != skip.Unit || !IsWildcard(unused) || !IsWildcard(suffix)
                || !IsWildcard(otherSkip) || !IsWildcard(otherSuffix) || !HasBinaryRemainder(rest) || !HasBinaryRemainder(remaining)
                || (long)width + 1 + count > (long)length * slice.Unit || (width + 1 + count) % slice.Unit != 0
                || !DistinctBindings(
                    packet,
                    alias,
                    option,
                    prefix,
                    end,
                    number,
                    selector
                ) || !DistinctBindings(
                    packet,
                    alias,
                    option,
                    prefix,
                    end,
                    tag
                )
                || !IndependentVariables(
                    [ignored],
                    packet,
                    alias,
                    option,
                    prefix,
                    end,
                    tag
                )
                || new[] { packet, alias, option, prefix, end, number, selector, ignored, tag }.Any(v => record.Fields.ContainsKey(v.Name))
                || prefix.Name != subject.Name || selector.Name != asserted.Name || packet.Name != original.Name || alias.Name != target.Name
                || index != seed || update.Arity != record.Count || record.Count >= RecordUpdateArityLimit || update.Name != record.Tag.Name
                || set.Name != number.Name || value.Name != option.Name || header.Name != prefix.Name || tail.Name != end.Name
                || tag.Name != a.Name || tag.Name != c.Name || !first.Equals(expect) || first.Equals(other)
                || first.Value < 0 || first.Value > 1 || other.Value < 0 || other.Value > 1 || setup.Function != forward.Function
                || !MatchesVariables(
                    forward.Arguments,
                    packet,
                    alias,
                    option,
                    prefix,
                    end
                )
                || !localFunctions.ContainsKey((setup.Function, 5)) || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return null;
            }

            return new(
                record,
                seed,
                mode,
                slice,
                length,
                integer,
                width,
                bit,
                count,
                initial,
                first,
                other,
                expected,
                threshold,
                check,
                choice,
                setup,
                forward
            );
        }

        private void EmitCursorPosition(int context, int target, int live)
        {
            owner.Op(GetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, target);
            owner.Operand(BeamWire.UnsignedTag, live);
        }

        private void EmitCursorRestore(
            int context,
            int position,
            int target,
            int live
        )
        {
            owner.Op(SetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(XRegisterTag, target);
            owner.Operand(BeamWire.UnsignedTag, live);
        }

        private bool TryEmitMatchedCursorForward(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadCursorPrefix(function) is not { } plan
                || !localFunctions.TryGetValue((plan.Setup.Function, 5), out var target)
                || ReadResumedPacket(target) is null || !HasPrefixedCursorInputs(target))
            {
                return false;
            }

            int existing = Label();
            int test = Label();
            int pass = Label();
            int restore = Label();
            int mismatch = Label();
            int miss = Label();
            owner.Op(StartBinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 3);
            EmitCursorPosition(3, 0, 4);
            EmitBitMatchHeader(
                3,
                restore,
                9,
                plan.Width * plan.Slice.Unit,
                BitSyntaxDefaults.BinaryUnit
            );
            EmitBitSegment(
                plan.Slice,
                plan.Width,
                4,
                XRegisterTag,
                4
            );
            EmitCursorPosition(3, 5, 5);
            owner.EmitRecordTest(
                restore,
                XRegisterTag,
                1,
                plan.State.Tag,
                plan.State.Count
            );
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 6);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 6);
            EmitBitMatchHeader(
                6,
                miss,
                17,
                plan.Bits + 1 + plan.Skip,
                BitSyntaxDefaults.BinaryUnit
            );
            EmitBitSegment(
                plan.Number,
                plan.Bits,
                7,
                XRegisterTag,
                7
            );
            EmitBitSegment(
                plan.Selector,
                1,
                8,
                XRegisterTag,
                8
            );
            owner.Operand(AtomTag, owner.Intern(SkipBits));
            owner.Operand(BeamWire.UnsignedTag, plan.Skip);
            owner.EmitTuplePart(1, plan.Seed, 6);
            owner.EmitAtomTest(6, plan.Default.Name, existing);
            TestBit(plan.First, mismatch);
            EmitOwnedRecordHeap(plan.State.Count + 1, 8);
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, plan.State.Count);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, plan.Seed + 1);
            owner.EmitTypedRegister(
                7,
                IntegerTypeBits,
                0,
                UnsignedCeiling(plan.Bits)
            );
            Forward(plan.Setup);
            Mark(existing);
            owner.EmitTuplePart(1, plan.Flag, 6);
            TestBit(plan.First, test);
            owner.Op(NumericNotEqualTest, LabelTag, pass);
            owner.Operand(XRegisterTag, 6);
            owner.LiteralOperand(plan.Expected);
            Mark(test);
            TestBit(plan.Other, miss);
            owner.Op(IsGreaterOrEqual, LabelTag, miss);
            owner.Operand(XRegisterTag, 6);
            owner.LiteralOperand(plan.Threshold);
            Mark(pass);
            Forward(plan.Forward);
            Mark(restore);
            EmitCursorRestore(
                3,
                0,
                0,
                4
            );
            JumpTo(failure);
            Mark(mismatch);
            owner.EmitLine(new(plan.Assert.PreprocessorFile ?? location.File, plan.Assert.SourceLine));
            owner.instructions.WriteByte(BadMatch);
            owner.LiteralOperand(plan.First);
            Mark(miss);
            if (CaseSourceLocation(plan.Decision) is { } source)
            {
                owner.EmitLine(source);
            }
            owner.Op(CaseEnd, XRegisterTag, 4);

            return true;

            void TestBit(Integer value, int rejected)
            {
                owner.Op(ExactEqualTest, LabelTag, rejected);
                owner.EmitTypedRegister(
                    8,
                    IntegerTypeBits,
                    0,
                    1
                );
                owner.LiteralOperand(value);
            }

            void Forward(Expr.Call call)
            {
                EmitCursorRestore(
                    3,
                    0,
                    0,
                    6
                );
                owner.Op(SetBinaryPosition, XRegisterTag, 3);
                owner.Operand(XRegisterTag, 5);
                owner.Op(Swap, XRegisterTag, 3);
                owner.Operand(XRegisterTag, 4);
                EmitPreparedTail(call, location);
            }
        }

        private bool HasPrefixedCursorInputs(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Body: Expr.Sequence { Items: [Expr.Match { Value: Expr.RecordAccess read }, ..] } }]
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return HasOnlyLocalCalls(
                function,
                5,
                (caller, site) => ReadCursorPrefix(caller) is { } prefix
                && prefix.State.Count == read.Arity && prefix.State.Tag.Name == read.Name
                && (ReferenceEquals(site, prefix.Setup) || ReferenceEquals(site, prefix.Forward))
            );
        }

        private Action<int>? ReadResumedPacket(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state, Erlang.Pattern.Variable option,
                        Erlang.Pattern.Variable prefix, BitPattern
                    {
                        Segments: [
                        { Value: Erlang.Pattern.Variable amount, Specification: var integer },
                        { Value: Erlang.Pattern.Variable content, Specification: var tail }]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [var left, var right,
                            Expr.Match { Pattern: Erlang.Pattern.Variable stamp, Value: var get },
                            Expr.Match { Pattern: Erlang.Pattern.Variable extra, Value: Expr.Call derive },
                            Expr.Match { Pattern: Erlang.Pattern.Variable computed, Value: Expr.Call process },
                            Expr.Match { Pattern: Erlang.Pattern.Variable built, Value: var construct },
                            Expr.Match
                        {
                            Pattern: BitPattern
                            {
                                Segments: [
                                { Value: var ignored, Specification: { Type: BitSegmentTypes.Binary } skip },
                                { Value: Erlang.Pattern.Variable result, Specification: var remainder }]
                            },
                            Value: Expr.Call { Arguments: [var wrap] } encode
                        } match,
                            Expr.Match { Pattern: Erlang.Pattern.Variable step, Value: Expr.RecordAccess { Value: Expr.Variable source } read },
                            Expr.Tuple
                        {
                            Items: [Expr.Literal tag, var binary, Expr.RecordUpdate
                            {
                                Value: Expr.Variable basis, Fields: [
                                {
                                    Index: var field, Value: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Variable current,
                                        Right: Expr.Literal { Value: Integer increment }
                                    } advance
                                },
                                { Index: var saved, Value: Expr.Tuple { Items: [Expr.Literal key, Expr.Variable remember] } }]
                            } update]
                        }]
                    }
                }]
                || state.Name != source.Name || basis.Name != state.Name || !ReadUnsignedWidth(integer, out int width)
                || !HasBinaryRemainder(tail) || !HasBinaryRemainder(remainder) || !IsWildcard(ignored) || FixedSize(skip) is not int size || size <= 0
                || ReadProjectedFields(
                    left,
                    state.Name,
                    read.Name,
                    read.Arity
                ) is not { } a
                || ReadProjectedFields(
                    right,
                    state.Name,
                    read.Name,
                    read.Arity
                ) is not { } b
                || !DistinctBindings(
                    input,
                    state,
                    option,
                    prefix,
                    amount,
                    content,
                    stamp,
                    extra,
                    computed,
                    built,
                    result,
                    step,
                    a.First,
                    b.First
                )
                || !IndependentVariables(
                    [a.Last, b.Last],
                    input,
                    state,
                    option,
                    prefix,
                    amount,
                    content,
                    stamp,
                    extra,
                    computed,
                    built,
                    result,
                    step,
                    a.First,
                    b.First
                )
                || ReadCountEffect(get) is not { } clock || !MatchesVariables(derive.Arguments, option, stamp)
                || !MatchesVariables(
                    process.Arguments,
                    input,
                    state,
                    option,
                    stamp,
                    extra
                )
                || new[] { derive, process, encode }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || update.Name != read.Name || update.Arity != read.Arity || read.Arity >= RecordUpdateArityLimit || field != read.Index
                || field >= saved || current.Name != step.Name || remember.Name != computed.Name
                || ReadProviderTuple(construct) is not { } inner || ReadProviderTuple(wrap) is not { } outer
                || outer.Items is not [.., Expr.List { Tail: null, Items: [Expr.Variable item] }] || item.Name != built.Name
                || ReadDynamicFields(binary) is not
                {
                    Parts: [
                    { Kind: BinaryAppendSegment, Value: Expr.Variable header, Unit: BitSyntaxDefaults.BinaryUnit },
                    {
                        Kind: BitSegmentTypes.Integer, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Plus,
                            Left: Expr.Variable count, Right: Expr.Literal { Value: Integer add }
                        } plus
                    },
                    { Kind: BitSegmentTypes.Binary, Value: Expr.Variable body, Size: Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } } },
                    { Kind: BitSegmentTypes.Binary, Value: Expr.Variable rest, Size: Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } } }]
                } fields
                || header.Name != prefix.Name || count.Name != amount.Name || body.Name != content.Name || rest.Name != result.Name
                || TermOrderLowerBound(add) is not long low || low > long.MaxValue - UnsignedCeiling(width))
            {
                return null;
            }

            var literals = new List<Term>();
            foreach (var part in outer.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(ReadProviderTuple(part) ?? part, out var literal))
                {
                    return null;
                }
                literals.Add(literal);
            }
            var reads = inner.Items.OfType<Expr.RecordAccess>().ToArray();
            if (reads.Any(fieldRead => !SameFieldOwner(read, fieldRead)) || reads.Length + 2 >= FirstReservedXRegister)
            {
                return null;
            }
            var operands = new List<Action>();
            var sources = new Dictionary<string, int> { [stamp.Name] = 0, [computed.Name] = 1, [option.Name] = 6, [extra.Name] = 8 };
            Expr.Call? convert = null;
            foreach (var term in inner.Items)
            {
                if (term is Expr.Variable name && sources.TryGetValue(name.Name, out int slot))
                {
                    operands.Add(() => owner.Operand(YRegisterTag, slot));
                }
                else if (term is Expr.Variable variable && variable.Name == a.First.Name)
                {
                    operands.Add(() => owner.Operand(XRegisterTag, reads.Length + 1));
                }
                else if (term is Expr.Call call && convert is null && MatchesVariables(call.Arguments, b.First) && TryResolveOrdinaryCallTarget(call, out _))
                {
                    convert = call;
                    operands.Add(() => owner.Operand(XRegisterTag, 0));
                }
                else if (term is Expr.RecordAccess fieldRead)
                {
                    int register = Array.IndexOf(reads, fieldRead) + 1;
                    operands.Add(() => owner.Operand(XRegisterTag, register));
                }
                else if (TryFoldSourceConstant(term, out var literal))
                {
                    operands.Add(() => owner.LiteralOperand(literal));
                }
                else
                {
                    return null;
                }
            }
            if (convert is null)
            {
                return null;
            }

            return failure =>
            {
                int restore = Label();
                int invalid = Label();
                int secondBad = Label();
                int firstBad = Label();
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(ResumeMatchContext));
                owner.Operand(BeamWire.UnsignedTag, 5);
                owner.Operand(XRegisterTag, 4);
                owner.Operand(XRegisterTag, 4);
                EmitCursorPosition(4, 5, 5);
                EmitBitMatchHeader(
                    4,
                    restore,
                    13,
                    width,
                    BitSyntaxDefaults.NumericUnit
                );
                EmitBitSegment(
                    integer,
                    width,
                    5,
                    XRegisterTag,
                    5
                );
                EmitTailCommand(6, BitSyntaxDefaults.NumericUnit, 4);
                owner.EmitTuplePart(1, a.Read.Index, 6);
                owner.EmitTupleCheck(6, 2, firstBad);
                owner.EmitTuplePart(1, b.Read.Index, 7);
                owner.EmitTupleCheck(7, 2, secondBad);
                // The count precedes the remaining binary in definition order.
                EmitFrameAllocation(8, 9);
                EmitFrameInitialization(0, 1);
                int[] savedInputs = [7, 6, 4, 5, 3, 2, 1, 0];
                for (int i = 0; i < savedInputs.Length; i++)
                {
                    SaveOutgoingX(savedInputs[i], i + 1);
                }
                owner.EmitConstant(clock.Value, 0);
                var at = EmitBranchCall(clock.Call, location);
                SaveOutgoingX(0, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(6, 0);
                at = EmitBranchCall(derive, at);
                ReloadOutgoingY(6, 2);
                ReloadOutgoingY(7, 1);
                ReloadOutgoingY(8, 4);
                SaveOutgoingX(0, 8);
                ReloadOutgoingY(0, 3);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 4);
                at = EmitBranchCall(process, at);
                owner.EmitTuplePart(
                    1,
                    0,
                    1,
                    YRegisterTag
                );
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(convert, at);
                EmitOwnedRecordHeap(inner.Items.Count + outer.Items.Count + 2 + ConsHeapWords, 1);
                for (int i = 0; i < reads.Length; i++)
                {
                    owner.EmitTuplePart(
                        7,
                        reads[i].Index,
                        i + 1,
                        YRegisterTag
                    );
                }
                owner.EmitTuplePart(
                    2,
                    0,
                    reads.Length + 1,
                    YRegisterTag
                );
                owner.EmitTupleHeader(XRegisterTag, operands.Count, 0);
                foreach (var emit in operands)
                {
                    emit();
                }
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                owner.EmitTupleHeader(XRegisterTag, outer.Items.Count, 0);
                foreach (var literal in literals)
                {
                    owner.LiteralOperand(literal);
                }
                owner.Operand(XRegisterTag, 0);
                owner.EmitSlotKills([0, 2, 6, 8]);
                at = EmitBranchCall(encode, at);
                EmitBitMatchStart(1, invalid);
                EmitBitMatchHeader(
                    1,
                    invalid,
                    9,
                    size * skip.Unit,
                    remainder.Unit
                );
                owner.Operand(AtomTag, owner.Intern(SkipBits));
                owner.Operand(BeamWire.UnsignedTag, size * skip.Unit);
                EmitTailCommand(2, remainder.Unit, 0);
                owner.EmitArithmeticLine(plus.SourceLine, ref at);
                EmitCheckedArithmetic(plus.Operator, 1);
                owner.EmitTypedRegister(
                    4,
                    IntegerTypeBits,
                    0,
                    UnsignedCeiling(width),
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(add);
                owner.Operand(XRegisterTag, 1);
                at = EmitDynamicFields(
                    fields,
                    2,
                    0,
                    0,
                    at,
                    i =>
                {
                    if (i == 1)
                    {
                        owner.EmitTypedRegister(
                            1,
                            IntegerTypeBits,
                            low,
                            low + UnsignedCeiling(width)
                        );
                    }
                    else if (i == 3)
                    {
                        owner.EmitTypedRegister(0, MatchableTypeBits, unit: remainder.Unit);
                    }
                    else
                    {
                        owner.EmitTypedRegister(
                            i == 0 ? 5 : 3,
                            MatchableTypeBits,
                            registerTag: YRegisterTag,
                            unit: BitSyntaxDefaults.BinaryUnit
                        );
                    }
                }
                );
                owner.EmitTuplePart(
                    7,
                    read.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitArithmeticLine(advance.SourceLine, ref at);
                EmitCheckedArithmetic(advance.Operator, 2);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(increment);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(read.Arity + 8, 2);
                owner.EmitTupleHeader(XRegisterTag, 2, 2);
                owner.LiteralOperand(key.Value);
                owner.Operand(YRegisterTag, 1);
                owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
                owner.Operand(BeamWire.UnsignedTag, read.Arity);
                owner.EmitTypedRegister(7, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, field + 1);
                owner.EmitTypedRegister(1, NumberTypeBits);
                owner.Operand(BeamWire.UnsignedTag, saved + 1);
                owner.EmitTypedRegister(2, TupleTypeBits);
                owner.EmitTupleHeader(XRegisterTag, 3, 0);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitFrameReturn(9);
                Mark(restore);
                EmitCursorRestore(
                    4,
                    5,
                    4,
                    5
                );
                JumpTo(failure);
                EmitBinaryDetailBadMatch(invalid, match, encode);
                EmitProjectedFailure(secondBad, b, 7);
                EmitProjectedFailure(firstBad, a, 6);
            };
        }

        private void EmitTailCommand(int live, int unit, int destination)
        {
            owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, unit);
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitResumedPacket(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 5
                || ReadResumedPacket(function) is not { } emit || !HasPrefixedCursorInputs(function))
            {
                return false;
            }
            emit(failure);

            return true;
        }
    }
}
