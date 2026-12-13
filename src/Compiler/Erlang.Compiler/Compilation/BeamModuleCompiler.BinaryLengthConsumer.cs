using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RangeCollection(
            Expr.Call Split,
            Expr.Call Convert,
            Expr.Call Recur,
            Expr.Binary Advance
        );

        private RangeCollection? ReadRangeCollection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [BitPattern { Segments: [] }, ..], Body: var empty } initial,
                {
                    Patterns: [Pattern.Variable data, Pattern.Variable state, Pattern.Variable current, Pattern.Variable end],
                    Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable lower, Right: Expr.Variable upper },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable chunk, Pattern.Variable tail] },
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable source, Expr.Bits { Segments: [] }] } split
                        },
                        Expr.List
                        {
                            Items: [Expr.Tuple
                            {
                                Items: [Expr.Variable index,
                            Expr.Call { Arguments: [Expr.Variable value, Expr.Variable context] } convert]
                            }],
                            Tail: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable next, Expr.Variable other, Expr.Binary step, Expr.Variable limit]
                            } recur
                        }]
                    }
                },
                { Guard: null, Body: var done } fallback]
                || !HasUnconditionalParameters(fallback) || !HasUnconditionalParameters(initial with { Patterns = initial.Patterns.Skip(1).ToArray() })
                || !TryFoldSourceConstant(empty, out var a) || a is not Nil || !TryFoldSourceConstant(done, out var b) || b is not Nil
                || !DistinctBindings(
                    data,
                    state,
                    current,
                    end,
                    chunk,
                    tail
                )
                || lower.Name != current.Name || upper.Name != end.Name || data.Name != source.Name
                || current.Name != index.Name || value.Name != chunk.Name || context.Name != state.Name || tail.Name != next.Name
                || other.Name != state.Name || limit.Name != end.Name || !IsPositiveIncrement(step, current.Name)
                || recur.Function != function.Name || !TryResolveOrdinaryCallTarget(convert, out _)
                || !localFunctions.TryGetValue((split.Function, 2), out var callee) || owner.IsDeclaredNative((split.Function, 2))
                || callee.Clauses.Any(row => row.Body is not Expr.Tuple { Items.Count: 2 }
                    && !(row.Body is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 2 } call && call.Function == split.Function))
                || !HasOnlyLocalCalls(
                    function,
                    4,
                    (_, call) => ReferenceEquals(call, recur)
                    || call.Arguments is [_, _, Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus },
                        Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus }]
                ))
            {
                return null;
            }

            return new(
                split,
                convert,
                recur,
                step
            );
        }

        private static bool IsWritableSeed(FunctionDefinition function, Expr.Call call) =>
            function.Clauses is [{ Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Call invocation }]
            && ReferenceEquals(call, invocation) && call.Arguments is [Expr.Variable argument, Expr.Bits { Segments: [] }]
            && input.Name != VariableScopeNames.Wildcard && argument.Name == input.Name;

        private void EmitWritableSeed(int slot)
        {
            owner.EmitConstant(Term.I(BinaryComprehensionInitialCapacity), 0);
            owner.instructions.WriteByte(InitializeWritableBinary);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(slot, 0);
        }

        private bool TryEmitRangeCollection(FunctionDefinition function)
        {
            if (function.Clauses is [{ Body: Expr.Call { Module: null, DynamicRemote: false } call }]
                && IsWritableSeed(function, call) && localFunctions.TryGetValue((call.Function, 2), out var callee)
                && !owner.exportedFunctions.Contains((callee.Name, 2))
                && callee.Clauses is [_, _, { Body: Expr.Call { Arguments: [_, Expr.Bits { Segments.Count: 2 }] } }, _])
            {
                EmitBranchFrame(1, 0);
                EmitWritableSeed(0);
                EmitTailLocal(owner.LocalCallTarget(call.Function, 2, entries[(call.Function, 2)]), 2, 1);

                return true;
            }

            if (ReadRangeCollection(function) is not { } plan)
            {
                return false;
            }

            int done = Label();
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(new BitString([]));
            owner.Op(IsGreaterOrEqual, LabelTag, done);
            owner.EmitTypedRegister(3, NumberTypeBits);
            owner.EmitTypedRegister(2, NumberTypeBits);
            EmitBranchFrame(4, 0);
            EmitWritableSeed(3);
            EmitFrameInitialization(3, 4);
            var at = EmitBranchCall(plan.Split, location);
            owner.EmitTuplePart(0, 0, 1);
            SaveRequestField(0, 1, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            ReloadOutgoingY(2, 1);
            at = EmitBranchCall(plan.Convert, at);
            owner.EmitArithmeticLine(plan.Advance.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Advance.Operator, 1);
            owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(((Expr.Literal)plan.Advance.Right).Value);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 4);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(0, 3);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            EmitBranchCall(plan.Recur, at);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            Mark(done);
            owner.EmitLiteralReturn(Nil.Value);

            return true;
        }

        private void EmitRangeTrim(int removed, int remaining)
        {
            owner.Op(TrimFrame, BeamWire.UnsignedTag, removed);
            owner.Operand(BeamWire.UnsignedTag, remaining);
        }

        private sealed record BinaryLengthConsumer(
            Expr.Call Decode,
            Expr.Call Forward,
            Atom Marker,
            Atom ResultTag,
            Expr.Match Split,
            int Reader,
            int Target
        );

        private bool TryEmitBinaryLengthConsumer(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null
                || recursiveClosure is not null || ReadBinaryLengthConsumer(function) is not { } plan)
            {
                return false;
            }

            const int size = 1;
            const int context = 2;
            int definite = Label();
            int invalid = Label();
            EmitFrameAllocation(1, 0);
            owner.EmitCallLine(plan.Decode, location);
            owner.EmitFieldCall(1, plan.Reader);
            owner.EmitTupleElement(0, size);
            owner.EmitTupleElement(1, 0);
            owner.Op(ExactEqualTest, LabelTag, definite);
            owner.EmitTypedRegister(size, AtomTypeBits | IntegerTypeBits, lower: 0);
            owner.LiteralOperand(plan.Marker);
            EmitTailLocal(plan.Target, arity: 1, frame: 0);

            Mark(definite);
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, context);
            owner.Op(SkipBinaryBits, LabelTag, invalid);
            owner.EmitTypedRegister(context, MatchableTypeBits, unit: BitSyntaxDefaults.BitStringUnit);
            owner.EmitTypedRegister(size, IntegerTypeBits, lower: 0);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            EmitTaggedRegisterResult(plan.ResultTag);
            owner.EmitFrameReturn(0);

            Mark(invalid);
            var previous = CallLocation(plan.Decode, location);
            owner.EmitArithmeticLine(plan.Split.SourceLine, ref previous);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private BinaryLengthConsumer? ReadBinaryLengthConsumer(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable source]
                        } decode,
                        Clauses:
                            [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom marker }, Pattern.Variable forwarded] }],
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable argument]
                                } forward
                            },
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Variable length, Pattern.Variable bytes] }],
                                Body: Expr.Sequence
                                {
                                    Items:
                                        [
                                            Expr.Match
                                        {
                                            Pattern: BitPattern
                                            {
                                                Segments:
                                                    [
                                                    {
                                                        Value: var ignored,
                                                        Specification:
                                                        {
                                                            Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.BinaryUnit,
                                                            Signed: false, Endian: BitByteOrders.Big, Size: Expr.Variable count
                                                        }
                                                    },
                                                    {
                                                        Value: Pattern.Variable remainder,
                                                        Specification:
                                                        {
                                                            Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null
                                                        }
                                                    }
                                                    ]
                                            },
                                            Value: Expr.Variable binary
                                        } split,
                                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable rest] }
                                        ]
                                }
                            }
                            ]
                    }
                }
                ]
                || source.Name != input.Name || argument.Name != forwarded.Name || count.Name != length.Name
                || binary.Name != bytes.Name || rest.Name != remainder.Name || !IsWildcard(ignored)
                || !DistinctBindings(input, forwarded)
                || !DistinctBindings(
                    input,
                    length,
                    bytes,
                    remainder
                )
                || !entries.TryGetValue((forward.Function, 1), out int target)
                || !entries.TryGetValue((decode.Function, 1), out int reader)
                || !localFunctions.TryGetValue((decode.Function, 1), out var decoder)
                || ReadBinaryLengthPrefix(decoder) is not { } plan || !plan.Indefinite.Equals(marker)
                || !HasBinaryLocalArgument(decoder, binaryRecursion: null, trackBinaryPairResults: true))
            {
                return null;
            }

            return new(
                decode,
                forward,
                marker,
                tag,
                split,
                reader,
                target
            );
        }
    }
}
