using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BinaryChoice(
            Expr.If Decision,
            int Field,
            Expr.Call Convert,
            Atom Absent,
            BitString Default
        );

        private sealed record MeasuredBinaryChoice(Expr.Call Size, BinaryChoice Measure, BinaryChoice Replay);

        private sealed record MeasuredProjectionRow(
            Expr.Bits Bits,
            List<BinaryConstructionSegment> Segments,
            List<MeasuredBinaryChoice> Pairs,
            List<int> Scalars
        );

        // A successful if admits exactly binary | list | the tested atom.
        // Numeric equality is identical to exact equality for an atom.
        // list_to_binary remains a call: a list need not be valid iodata.
        private BinaryChoice? ReadBinaryChoice(Expr value, EventRecord input)
        {
            if (value is not Expr.If
                {
                    Clauses: [
                    { Guard: { } binary, Patterns.Count: 0, Body: Expr.Variable source },
                    {
                        Guard: { } list, Patterns.Count: 0,
                        Body: Expr.Call
                        {
                            Function: AutoImportNames.ListToBinary, DynamicRemote: false,
                            Arguments: [Expr.Variable argument]
                        } convert
                    },
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                            Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom missing }
                        },
                        Patterns.Count: 0, Body: var fallback
                    }
                    ]
                } choice
                || !input.Fields.TryGetValue(source.Name, out int index)
                || argument.Name != source.Name || tested.Name != source.Name
                || !IsDirectStateBif(binary, AutoImportNames.IsBinary, source.Name)
                || !IsDirectStateBif(list, AutoImportNames.IsList, source.Name)
                || !owner.ResolvesErlangBif(convert)
                || !AttributeLiteral.TryNormalizeConstant(fallback, out Term literal)
                || literal is not BitString { IsBinary: true } bytes)
            {
                return null;
            }

            return new(
                choice,
                index,
                convert with
                {
                    Module = ErlangModuleNames.Module
                },
                missing,
                bytes
            );
        }

        private MeasuredProjectionRow? ReadMeasuredProjectionRow(Expr.Bits bits, EventRecord input)
        {
            var segments = ReadBinaryConstruction(bits);
            var pairs = new List<MeasuredBinaryChoice>();
            var scalars = new List<int>();
            for (int i = 0; i < segments.Count; i++)
            {
                var current = segments[i];
                if (current.Bytes is not null)
                {
                    continue;
                }

                if (current is not
                    {
                        Kind: BitSegmentTypes.Integer,
                        Size: Expr.Literal { Value: Integer { Value.Sign: > 0 } }
                    })
                {
                    return null;
                }

                if (current.Value is Expr.Variable field && input.Fields.TryGetValue(field.Name, out int index))
                {
                    scalars.Add(index);
                    continue;
                }

                if (scalars.Count != 0 || i + 1 >= segments.Count || current.Value is not Expr.Call
                    {
                        Function: AutoImportNames.ByteSize, DynamicRemote: false, Arguments: [var conversion]
                    } size
                    || !owner.ResolvesErlangBif(size)
                    || segments[i + 1] is not
                    {
                        Kind: BitSegmentTypes.Binary, Bytes: null, Unit: BitSyntaxDefaults.BinaryUnit,
                        Size: Expr.Literal { Value: Atom { Name: BitSizeAtoms.All } }, Value: var repeated
                    }
                    || ReadBinaryChoice(conversion, input) is not { } measure
                    || ReadBinaryChoice(repeated, input) is not { } replay
                    || measure.Field != replay.Field || !measure.Absent.Equals(replay.Absent))
                {
                    return null;
                }

                pairs.Add(new(size, measure, replay));
                i++;
            }

            return pairs.Count == 0 || pairs.Count * 2 + 1 >= FirstReservedXRegister
                || scalars.Count + 1 >= FirstReservedXRegister ? null : new(
                    bits,
                    segments,
                    pairs,
                    scalars
                );
        }

        private bool TryEmitMeasuredProjectionRows(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || !function.Clauses.Any(row => row.Body is Expr.Bits bits
                    && bits.Segments.Any(item => item.Value is Expr.If)))
            {
                return false;
            }

            var rows = new SortedDictionary<int, (Atom Tag, BitString? Constant, MeasuredProjectionRow? Plan)>();
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [var head] }
                    || ReadEventRecord(head) is not { Alias: null } input || rows.ContainsKey(input.Count))
                {
                    return false;
                }

                if (AttributeLiteral.TryNormalizeConstant(row.Body, out Term value) && value is BitString constant)
                {
                    rows.Add(input.Count, (input.Tag, constant, null));
                }
                else if (row.Body is Expr.Bits bits && ReadMeasuredProjectionRow(bits, input) is { } plan)
                {
                    rows.Add(input.Count, (input.Tag, null, plan));
                }
                else
                {
                    return false;
                }
            }

            if (rows.Count == 1 && rows.Values.Single().Plan is { } single)
            {
                EmitDetailRecordTest(
                    0,
                    rows.Keys.Single(),
                    rows.Values.Single().Tag,
                    failure
                );
                EmitMeasuredProjectionRow(single);

                return true;
            }

            if (rows.Count < 2 || rows.Values.All(row => row.Plan is null))
            {
                return false;
            }

            var arms = rows.Reverse().Select(row => (row.Key, row.Value, Label: Label())).ToArray();
            EmitProjectionTest(IsTuple, 0, failure);
            owner.EmitKnownTupleArities(failure, arms.Reverse().Select(arm => (arm.Key, arm.Label)).ToArray());
            foreach (var (_, row, entry) in arms)
            {
                Mark(entry);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, row.Tag.Name, failure);
                if (row.Constant is not null)
                {
                    owner.EmitLiteralReturn(row.Constant);
                }
                else
                {
                    EmitMeasuredProjectionRow(row.Plan!);
                }
            }

            return true;
        }


        private void EmitMeasuredProjectionRow(MeasuredProjectionRow plan)
        {
            // Each projection is live across its size call and repeated
            // conversion. The first source and the record initialize the
            // upper Y slots before any operation can collect.
            int root = 2 * plan.Pairs.Count;
            EmitGeneralFrame(1, initializedByMoves: 2, slots: root + 1);
            SaveOutgoingX(0, root);

            var at = location;
            var failures = new Dictionary<BeamSourceLocation, int>();
            for (int index = 0; index < plan.Pairs.Count; index++)
            {
                var pair = plan.Pairs[index];
                int slot = root - 1 - 2 * index;
                if (index == 0)
                {
                    EmitRangeProjection(0, pair.Measure.Field, slot);
                }
                else
                {
                    EmitSavedReplyField(
                        root,
                        pair.Measure.Field,
                        YRegisterTag,
                        slot
                    );
                }

                Convert(
                    pair.Measure,
                    slot,
                    replay: false,
                    retain: false
                );
                owner.EmitCallLine(pair.Size, at);
                at = CallLocation(pair.Size, at);
                EmitSizeInstruction(AutoImportNames.ByteSize, 0, 1);
                owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                owner.Operand(YRegisterTag, slot - 1);
                Convert(
                    pair.Replay,
                    slot,
                    replay: true,
                    retain: index + 1 < plan.Pairs.Count
                );
            }

            for (int i = 0; i < plan.Scalars.Count; i++)
            {
                owner.EmitTuplePart(
                    root,
                    plan.Scalars[i],
                    i + 1,
                    YRegisterTag
                );
            }

            EmitBinaryConstructionHeader(
                plan.Bits,
                plan.Segments,
                1 + plan.Scalars.Count,
                null,
                at
            );
            int pairIndex = 0;
            int scalarIndex = 0;
            foreach (var segment in plan.Segments)
            {
                if (EmitBinaryConstructionSegment(segment))
                {
                    continue;
                }

                int slot = root - 1 - 2 * pairIndex;
                if (segment.Kind == BitSegmentTypes.Binary)
                {
                    bool last = ++pairIndex == plan.Pairs.Count;
                    owner.EmitTypedRegister(
                        last ? 0 : slot,
                        MatchableTypeBits,
                        registerTag: last ? XRegisterTag : YRegisterTag,
                        unit: BitSyntaxDefaults.BinaryUnit
                    );
                }
                else if (segment.Value is Expr.Call)
                {
                    owner.EmitTypedRegister(
                        slot - 1,
                        IntegerTypeBits,
                        0,
                        MaximumBitSize,
                        YRegisterTag
                    );
                }
                else
                {
                    owner.Operand(XRegisterTag, ++scalarIndex);
                }

                owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
            }
            owner.EmitFrameReturn(root + 1);

            foreach (var (line, label) in failures)
            {
                Mark(label);
                if (line != at)
                {
                    owner.EmitLine(line);
                }

                owner.instructions.WriteByte(IfEnd);
            }

            void Convert(
                BinaryChoice choice,
                int slot,
                bool replay,
                bool retain
            )
            {
                int list = Label();
                int absent = Label();
                int join = Label();
                owner.Op(IsBinary, LabelTag, list);
                if (replay)
                {
                    owner.EmitTypedRegister(
                        slot,
                        AtomTypeBits | ProperListTypeBits | MatchableTypeBits,
                        registerTag: YRegisterTag,
                        unit: BitSyntaxDefaults.BinaryUnit
                    );
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }

                if (!retain)
                {
                    owner.MoveToX0(YRegisterTag, slot);
                }
                JumpTo(join);

                Mark(list);
                owner.Op(IsList, LabelTag, absent);
                if (replay)
                {
                    owner.EmitTypedRegister(slot, AtomTypeBits | ProperListTypeBits, registerTag: YRegisterTag);
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }

                owner.MoveToX0(YRegisterTag, slot);
                if (replay)
                {
                    EmitFrameInitialization(slot, slot + 1);
                }
                at = EmitBranchCall(choice.Convert, at);
                if (retain)
                {
                    SaveOutgoingX(0, slot);
                }
                JumpTo(join);

                Mark(absent);
                if (!replay)
                {
                    var line = choice.Decision.SourceLine == 0
                        ? at
                        : new BeamSourceLocation(choice.Decision.PreprocessorFile, choice.Decision.SourceLine);
                    if (!failures.TryGetValue(line, out int failed))
                    {
                        failed = Label();
                        failures.Add(line, failed);
                    }

                    owner.Op(ExactEqualTest, LabelTag, failed);
                    owner.Operand(YRegisterTag, slot);
                    owner.LiteralOperand(choice.Absent);
                }

                owner.EmitConstant(choice.Default, retain ? slot : 0, retain ? YRegisterTag : XRegisterTag);
                Mark(join);
            }
        }
    }
}
