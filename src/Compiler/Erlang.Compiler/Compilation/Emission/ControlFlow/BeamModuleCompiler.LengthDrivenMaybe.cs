using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MeasuredHeader(
            int Width,
            int Prefix,
            BigInteger Expected,
            BitSegment Block,
            int Size,
            BitSegment Length,
            int Bits,
            Erlang.Pattern.Variable Saved,
            Erlang.Pattern.Variable Count
        );

        private static MeasuredHeader? ReadMeasuredHeader(BitPattern pattern)
        {
            if (pattern.Segments is not
                [
                    ..,
                { Value: Erlang.Pattern.Variable saved, Specification: { Type: BitSegmentTypes.Binary } block },
                {
                    Value: Erlang.Pattern.Variable count,
                    Specification: { Type: BitSegmentTypes.Integer, Signed: false, Unit: BitSyntaxDefaults.NumericUnit } length
                }
                ]
                || FixedSize(block) is not int size || size <= 0 || FixedSize(length) is not int bits
                || bits <= 0 || bits >= sizeof(long) * BitSyntaxDefaults.BinaryUnit - 1)
            {
                return null;
            }

            int prefix = 0;
            var expected = BigInteger.Zero;
            foreach (var part in pattern.Segments.SkipLast(2))
            {
                if (FixedSize(part.Specification) is not int units || units < 0 || part.Specification.Unit <= 0
                    || units > (sizeof(long) * BitSyntaxDefaults.BinaryUnit - prefix) / part.Specification.Unit)
                {
                    return null;
                }

                int width = units * part.Specification.Unit;
                if (ReadFixedBitEquality(part, width) is not { } value)
                {
                    return null;
                }

                prefix += width;
                expected = (expected << width) | value;
            }

            if (block.Unit <= 0 || size > (int.MaxValue - prefix - bits) / block.Unit)
            {
                return null;
            }

            return new(
                prefix + size * block.Unit + bits,
                prefix,
                expected,
                block,
                size,
                length,
                bits,
                saved,
                count
            );
        }

        private bool TryEmitLengthDrivenMaybe(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                    Body: Expr.Maybe
                    {
                        Items: [
                                Expr.MaybeMatch
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom headerTag }, BitPattern header] },
                            Value: Expr.Call first
                        },
                                Expr.MaybeMatch
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                                            Erlang.Pattern.Literal { Value: Atom bodyTag },
                                            BitPattern
                                {
                                    Segments: [
                                        {
                                            Value: Erlang.Pattern.Variable payload,
                                            Specification: { Type: BitSegmentTypes.Binary, Size: Expr.Variable requested } block
                                        }
                                                ]
                                }
                                        ]
                            },
                            Value: Expr.Call second
                        },
                                Expr.Try
                        {
                            Body: Expr.Call use, After: null,
                            Clauses: [
                            {
                                Guard: null, Patterns: [BitPattern
                                {
                                    Segments: [
                                    { Value: Erlang.Pattern.Variable field, Specification: { Type: BitSegmentTypes.Binary } extracted },
                                                    var rest
                                                ]
                                }],
                                Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom accepted }, Expr.Variable result, Expr.Variable returned]
                                }
                            },
                            { Guard: null, Patterns: [BitPattern { Segments: [var whole] }], Body: var shortResult }
                                    ],
                            Catches: [
                                {
                                    Guard: null, Patterns: [
                                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, var reason, var trace] }
                                            ], Body: var caught
                                }
                                    ]
                        } attempt
                            ],
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom malformedTag }, BitPattern { Segments: [var malformed] }]
                            }],
                            Body: var invalid
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }], Body: var ended },
                                var otherwise
                            ]
                    } choice
                }
                ]
                || ReadMeasuredHeader(header) is not { } plan || requested.Name != plan.Count.Name
                || !DistinctBindings(
                    input,
                    context,
                    plan.Saved,
                    plan.Count,
                    payload,
                    field
                )
                || !MatchesVariables(second.Arguments, input, plan.Count) || !MatchesVariables(use.Arguments, payload, context)
                || ReadEntryCall(first, [input.Name, context.Name]) is not { } read
                || read.Moves.Select(m => m.Source).Distinct().Count() != read.Moves.Count
                || !TryResolveOrdinaryCallTarget(second, out var sm) || !TryResolveOrdinaryCallTarget(use, out var um)
                || FixedSize(extracted) is not int width || width <= 0 || extracted.Unit <= 0 || width > int.MaxValue / extracted.Unit
                || result.Name != field.Name || returned.Name != plan.Saved.Name
                || !IgnoredBits(rest) || !IgnoredBits(whole) || !IgnoredBits(malformed)
                || !IsEffectWildcard(reason) || !IsEffectWildcard(trace)
                || ReadUnchangedPair(otherwise, new HashSet<string>([input.Name, context.Name], StringComparer.Ordinal)) is not { } pass
                || pass.Equals(malformedTag)
                || !AttributeLiteral.TryNormalizeConstant(shortResult, out var incomplete)
                || !AttributeLiteral.TryNormalizeConstant(caught, out var rejected)
                || !AttributeLiteral.TryNormalizeConstant(invalid, out var mismatch)
                || !AttributeLiteral.TryNormalizeConstant(ended, out var finish)
                || TermOrder.Compare(incomplete, finish, exact: true) != 0)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            int restore = Label();
            int dispatch = Label();
            int badPayload = Label();
            int preserve = Label();
            int nonTuple = Label();
            int shortValue = Label();
            int unknown = Label();
            int failed = Label();

            // The raw first result is live until the complete header has
            // matched. Both reads share a failure dispatch on their original
            // value. No matching failure after the second call needs Y2.
            EmitBranchFrame(2, 3);
            EmitEntryCall(read);
            var at = CallLocation(first, location);
            SaveOutgoingX(0, 2);
            owner.EmitRecordTest(
                restore,
                XRegisterTag,
                0,
                headerTag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitCheckedBitContext(
                0,
                0,
                1,
                restore
            );
            int equals = (plan.Prefix + MaximumEqualityCommandBits - 1) / MaximumEqualityCommandBits;
            int operands = 2 + 4 * equals + 2 * 6;
            EmitBitMatchHeader(
                0,
                restore,
                operands,
                plan.Width,
                null
            );
            EmitFixedBitEquality(plan.Prefix, plan.Expected);
            EmitBitSegment(
                plan.Block,
                plan.Size,
                1,
                YRegisterTag,
                1
            );
            EmitBitSegment(
                plan.Length,
                plan.Bits,
                1,
                YRegisterTag,
                0
            );

            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(4, 0);
            owner.EmitSlotKills([2, 4]);
            at = EmitBranchCall(second with { Module = sm }, at);
            owner.EmitRecordTest(
                dispatch,
                XRegisterTag,
                0,
                bodyTag,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitCheckedBitContext(
                1,
                1,
                2,
                dispatch
            );
            owner.Op(GetBinarySegment, LabelTag, dispatch);
            owner.EmitMatchContext(1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                (1L << plan.Bits) - 1,
                YRegisterTag
            );
            owner.Operand(BeamWire.UnsignedTag, block.Unit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitBitMatchHeader(
                1,
                dispatch,
                2,
                0,
                null
            );

            owner.Op(TryEnter, YRegisterTag, 4);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(3, 1);
            owner.EmitSlotKills([0, 3]);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(use with { Module = um }, at);
            owner.Op(TryEnd, YRegisterTag, 4);

            // A non-bitstring raises try_clause. An undersized bitstring
            // instead reaches the fallback of the of-clauses.
            EmitCheckedBitContext(
                0,
                1,
                1,
                failed
            );
            EmitBitMatchHeader(
                1,
                shortValue,
                3 + 6,
                width * extracted.Unit,
                BitSyntaxDefaults.BitStringUnit
            );
            EmitBitSegment(
                extracted,
                width,
                2,
                XRegisterTag,
                0
            );
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(accepted);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(5);

            EmitMatchedExceptionClass(
                handler,
                4,
                kind,
                propagate
            );
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(5);
            EmitUncaughtException(propagate);
            Mark(restore);
            ReloadOutgoingY(2, 0);
            Mark(dispatch);
            owner.Op(IsTuple, LabelTag, nonTuple);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, unknown);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, unknown,
                new[] { (malformedTag, badPayload), (pass, preserve) }.OrderBy(item => item.Item1, AtomDispatchOrder));
            Mark(badPayload);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsBitString, LabelTag, unknown);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(mismatch, 0);
            owner.EmitFrameReturn(5);
            Mark(preserve);
            owner.EmitFrameReturn(5);
            Mark(nonTuple);
            owner.EmitAtomTest(0, marker.Name, unknown);
            Mark(shortValue);
            owner.EmitConstant(finish, 0);
            owner.EmitFrameReturn(5);
            Mark(unknown);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ErlangErrorReasons.ElseClause)), (XRegisterTag, 0));
            owner.EmitLine(new(choice.PreprocessorFile ?? location.File, choice.SourceLine));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 5);
            Mark(failed);
            owner.EmitLine(new(attempt.PreprocessorFile ?? location.File, attempt.SourceLine));
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;

            static bool IgnoredBits(BitPatternSegment part) =>
                IsEffectWildcard(part.Value) && part.Specification is
                { Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BitStringUnit };
        }
    }
}
