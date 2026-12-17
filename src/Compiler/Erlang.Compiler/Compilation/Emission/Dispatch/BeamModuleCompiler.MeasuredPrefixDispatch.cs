using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMeasuredPrefixDispatch(FunctionDefinition function)
        {
            if (ReadMeasuredPrefixDispatch(function) is not { } plan
                || plan.Fallback.Loop is not { } loop || ReadCountedCursorFold(loop) is not { } fold
                || !HasCountedCursorInputs(loop, fold.More))
            {
                return false;
            }

            int functionInfo = owner.nextLabel - 2;
            var starts = plan.Groups.Select(_ => (Open: Label(), Long: Label(), Next: Label())).ToArray();
            int slow = Label();
            int restore = Label();
            int badExtended = Label();
            int badFallback = Label();
            const int context = 1;
            const int original = 0;
            const int high = 2;
            const int flag = 3;
            const int checkpoint = 4;
            const int extra = 5;
            EmitBitMatchStart(context, functionInfo);
            EmitCursorPosition(context, original, high);
            for (int i = 0; i < starts.Length; i++)
            {
                var group = plan.Groups[i];
                var (open, indirect, next) = starts[i];
                EmitCommonField(group.Short);
                EmitMeasuredPrefixResult(group.Short, open);

                Mark(open);
                EmitCursorSeek(context, original);
                EmitCommonField(group.Open);
                EmitCursorExtract(
                    context,
                    next,
                    group.Open.Fields[1],
                    Width(group.Open.Fields[1]),
                    flag,
                    flag
                );
                EmitCursorPosition(context, checkpoint, checkpoint);
                EmitCursorLiteral(group.Open.Fields[1], flag, indirect);

                // Before the shared key has matched, neither long form can succeed on failure.
                int split = group.Open.KeyIndex == 2 ? group.Open.KeyIndex + 1 : group.Open.KeyIndex;
                EmitCursorRun(group.Open.Fields[2..split], extra, next);
                EmitMeasuredPrefixResult(group.Open, indirect);

                Mark(indirect);
                EmitCursorSeek(context, checkpoint);
                EmitMeasuredPrefixResult(group.Long, next);

                Mark(next);
                EmitCursorSeek(context, original);
            }

            EmitCursorRun(plan.Fallback.Fields, high, restore);
            EmitCursorPosition(context, checkpoint, checkpoint);
            int common = plan.Fallback.Fields.Length;
            var selector = plan.Extended.Fields[common];
            EmitCursorExtract(
                context,
                slow,
                selector,
                Width(selector),
                extra,
                extra
            );
            EmitCursorLiteral(selector, extra, slow);
            EmitCursorRun(
                plan.Extended.Fields[(common + 1)..],
                extra,
                slow,
                aligned: true,
                finalTarget: original
            );
            EmitMeasuredPrefixEnd(plan.Extended, badExtended);

            Mark(slow);
            EmitCursorSeek(context, checkpoint);
            EmitBinaryPrefixSuffix(
                context,
                restore,
                0,
                tailLive: null
            );
            EmitMeasuredPrefixEnd(plan.Fallback, badFallback);

            Mark(restore);
            EmitCursorRestore(
                context,
                original,
                0,
                high
            );
            JumpTo(functionInfo);
            EmitBinaryDetailBadMatch(badExtended, plan.Extended.Split, plan.Extended.Measure);
            EmitBinaryDetailBadMatch(badFallback, plan.Fallback.Split, plan.Fallback.Measure);

            return true;

            static int Width(BitPatternSegment field) => ReadCursorBitWidth(field)!.Value;

            void EmitCommonField(MeasuredPrefixRow row)
            {
                EmitCursorExtract(
                    context,
                    restore,
                    row.Fields[0],
                    Width(row.Fields[0]),
                    high,
                    high
                );
            }

            void EmitCursorLiteral(BitPatternSegment field, int register, int failure)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.EmitTypedRegister(
                    register,
                    IntegerTypeBits,
                    0,
                    CursorBitMask(Width(field))
                );
                owner.LiteralOperand(((Erlang.Pattern.Literal)field.Value).Value);
            }

            void EmitMeasuredPrefixResult(MeasuredPrefixRow row, int failure)
            {
                bool open = row.Constant is not null;
                bool guarded = row.Limit.HasValue;
                int key = open ? extra : checkpoint;
                int tail = guarded ? extra + 1 : original;
                int output = guarded ? original : context;
                int live = Math.Max(extra, tail) + 1;
                long bound = CursorBitMask(Width(row.Fields[row.KeyIndex]));
                if (open)
                {
                    int start = row.KeyIndex == 2 ? row.KeyIndex + 1 : row.KeyIndex;
                    EmitCursorRun(
                        row.Fields[start..],
                        start > row.KeyIndex ? extra + 1 : extra,
                        failure,
                        aligned: true,
                        tail: tail
                    );
                }
                else
                {
                    int start = row.Indirect ? 2 : 1;
                    EmitCursorRun(row.Fields[start..], start + 2, failure);
                    long? maximum = CursorBitMask(Width(row.Fields[^1]));
                    if (row.Indirect)
                    {
                        EmitMeasuredRead(
                            GetBinaryInteger,
                            context,
                            extra,
                            extra + 1,
                            IntegerTypeBits,
                            maximum,
                            failure
                        );
                        maximum = null;
                    }

                    EmitMeasuredRead(
                        GetBinarySegment,
                        context,
                        extra,
                        extra + 1,
                        IntegerTypeBits,
                        maximum,
                        failure
                    );
                    EmitBitMatchHeader(
                        context,
                        failure,
                        7,
                        0,
                        BitSyntaxDefaults.BinaryUnit
                    );
                    EmitByteTailOperands(extra + 1, tail);
                }

                if (row.Limit is long limit)
                {
                    EmitCursorCutoff(
                        key,
                        limit,
                        bound,
                        failure
                    );
                    bound = limit;
                }

                var previous = location;
                EmitPackedCursorField(
                    row.Join,
                    (XRegisterTag, high, CursorBitMask(Width(row.Fields[0]))),
                    (XRegisterTag, key, bound),
                    output,
                    (XRegisterTag, output),
                    live,
                    live,
                    ref previous
                );

                EmitOwnedRecordHeap(5, open ? Math.Max(output, tail) + 1 : live);
                owner.EmitTupleHeader(XRegisterTag, 4);
                if (row.Constant is { } constant)
                {
                    owner.LiteralOperand(constant);
                    owner.Operand(XRegisterTag, output);
                    owner.Operand(XRegisterTag, tail);
                    owner.LiteralOperand(new BitString([]));
                }
                else
                {
                    owner.Operand(XRegisterTag, flag);
                    owner.Operand(XRegisterTag, output);
                    owner.Operand(XRegisterTag, extra);
                    owner.Operand(XRegisterTag, tail);
                }

                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }

            void EmitMeasuredPrefixEnd(MeasuredPrefixEnd row, int badMatch)
            {
                const int slots = 3;
                EmitFrameAllocation(row.Partial is null ? checkpoint + 1 : extra + 1, slots);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(flag, 1);
                SaveOutgoingX(high, 2);
                var previous = location;
                long? bound = null;
                if (row.Partial is { } packed)
                {
                    long upper = CursorBitMask(Width(row.Fields.Skip(2).First(field => field.Value is Erlang.Pattern.Variable)));
                    long lower = CursorBitMask(Width(row.Fields[^1]));
                    long shifted = upper << (int)packed.Amount.Value;
                    bound = packed.Combine.Operator == ErlangOperators.Plus ? shifted + lower : shifted | lower;
                    EmitPackedCursorField(
                        packed,
                        (XRegisterTag, extra, upper),
                        (XRegisterTag, original, lower),
                        high,
                        (YRegisterTag, 0),
                        extra + 1,
                        high + 1,
                        ref previous
                    );
                }
                else
                {
                    EmitCursorSeek(context, checkpoint);
                }

                owner.MoveToX0(XRegisterTag, context);
                if (row.Seed is { } seed)
                {
                    previous = EmitBranchCall(seed, previous);
                    EmitPrimitiveStackProjection(0, 0);
                    owner.EmitTupleElement(1, 0);
                }

                previous = EmitBranchCall(row.Measure, previous);
                owner.EmitTupleElement(0, 1);
                owner.EmitTupleElement(1, 0);
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                EmitMeasuredRead(
                    GetBinarySegment,
                    2,
                    1,
                    3,
                    IntegerTypeBits | AtomTypeBits,
                    null,
                    badMatch
                );
                owner.Op(GetBinaryTail, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 3);
                EmitPackedCursorField(
                    row.Join,
                    (YRegisterTag, 2, CursorBitMask(Width(row.Fields[0]))),
                    (YRegisterTag, 0, bound),
                    2,
                    (XRegisterTag, 2),
                    2,
                    3,
                    ref previous
                );
                EmitOwnedRecordHeap(5, 3);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }

            void EmitCursorRun(
                BitPatternSegment[] fields,
                int live,
                int failure,
                bool aligned = false,
                int? tail = null,
                int? finalTarget = null
            )
            {
                int count = 3 + (tail.HasValue ? 4 : 0);
                int total = 0;
                bool literal = false;
                foreach (var field in fields)
                {
                    total += Width(field);
                    if (field.Value is Erlang.Pattern.Variable)
                    {
                        count += 6;
                        literal = false;
                    }
                    else if (!literal)
                    {
                        count += 4;
                        literal = true;
                    }
                }

                EmitBitMatchHeader(
                    context,
                    failure,
                    count,
                    total,
                    aligned ? BitSyntaxDefaults.BinaryUnit : BitSyntaxDefaults.BitStringUnit
                );
                for (int i = 0; i < fields.Length;)
                {
                    if (fields[i].Value is Erlang.Pattern.Variable)
                    {
                        int destination = i == fields.Length - 1 && finalTarget is int target ? target : live;
                        EmitBitSegment(
                            fields[i].Specification,
                            Width(fields[i]),
                            live,
                            XRegisterTag,
                            destination
                        );
                        i++;
                        live++;
                        continue;
                    }

                    int bits = 0;
                    long value = 0;
                    while (i < fields.Length && fields[i].Value is Erlang.Pattern.Literal { Value: Integer integer })
                    {
                        int width = Width(fields[i++]);
                        bits += width;
                        value = (value << width) | (long)integer.Value;
                    }

                    EmitFixedBitEquality(bits, value);
                }

                if (tail is int result)
                {
                    EmitByteTailOperands(live, result);
                }
            }
        }

        private void EmitMeasuredRead(
            byte opcode,
            int context,
            int size,
            int live,
            int types,
            long? upper,
            int failure
        )
        {
            owner.Op(opcode, LabelTag, failure);
            owner.EmitTypedRegister(context, MatchableTypeBits);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.EmitTypedRegister(
                size,
                types,
                0,
                upper
            );
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, size);
        }
    }
}
