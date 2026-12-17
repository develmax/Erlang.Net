using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SuffixRewrite(
            Expr.Call Read,
            Expr.Binary Amount,
            Expr.Bits Rewrite,
            List<BinaryConstructionSegment> Segments,
            int Width,
            System.Numerics.BigInteger Expected
        );

        private SuffixRewrite? ReadMeasuredSuffix(
            Expr.Case choice,
            Erlang.Pattern.Variable buffer,
            Erlang.Pattern.Variable count,
            Erlang.Pattern.Variable prefixLength,
            Erlang.Pattern.Variable[] scope
        )
        {
            if (choice is not
                {
                    Value: Expr.Call
                    {
                        Arguments: [
                            Expr.Variable input, Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable variable,
                            Right: Expr.Literal { Value: Integer }
                        } amount
                        ]
                    } read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [BitPattern
                        {
                            Segments: [
                            {
                                Value: Erlang.Pattern.Variable prefix,
                                Specification:
                                {
                                    Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: Expr.Variable bytes
                                }
                            }, _, ..
                                ]
                        } pattern],
                        Body: Expr.Bits
                        {
                            Segments: [
                            { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: null, Value: Expr.Variable retained },
                                    _, ..
                                ]
                        } rewrite
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Variable unchanged }
                    ]
                }
                || !TryResolveOrdinaryCallTarget(read, out var module) || input.Name != buffer.Name || variable.Name != count.Name
                || bytes.Name != prefixLength.Name || retained.Name != prefix.Name || original.Name != unchanged.Name
                || !DistinctBindings([.. scope, prefix]) || !DistinctBindings([.. scope, original])
                || ReadBinaryLiteral(new BitPattern(pattern.Segments.Skip(1).ToArray())) is not { Length: > 0 } suffix
                || rewrite.Segments.Skip(1).Any(segment =>
                    !AttributeLiteral.TryNormalizeConstant(new Expr.Bits([segment]), out var literal) || literal is not BitString { IsBinary: true }))
            {
                return null;
            }

            var segments = ReadBinaryConstruction(rewrite);
            if (segments.Count < 2 || segments[0].Kind != BinaryAppendSegment
                || segments.Skip(1).Any(segment => segment.Bytes is null) || suffix.Length > int.MaxValue / BitSyntaxDefaults.BinaryUnit)
            {
                return null;
            }

            return new(
                read with { Module = module },
                amount,
                rewrite,
                segments,
                suffix.Length * BitSyntaxDefaults.BinaryUnit,
                new System.Numerics.BigInteger(suffix, isUnsigned: true, isBigEndian: true)
            );
        }

        private void EmitMeasuredSuffix(SuffixRewrite plan, Term tag, BeamSourceLocation previous)
        {
            int unchanged = Label();
            EmitBitMatchStart(1, unchanged);
            owner.Op(GetBinarySegment, LabelTag, unchanged);
            owner.EmitMatchContext(1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTypedRegister(0, NumberTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, 2);
            int commands = 2 + 4 * (1 + (plan.Width - 1) / MaximumEqualityCommandBits);
            EmitBitMatchHeader(
                1,
                unchanged,
                commands,
                plan.Width,
                null
            );
            EmitFixedBitEquality(plan.Width, plan.Expected);

            owner.EmitArithmeticLine(plan.Rewrite.SourceLine, ref previous);
            owner.BeginBinaryConstruction(
                0,
                3,
                BitSyntaxDefaults.BinaryUnit,
                0,
                plan.Segments.Count,
                heapWords: 4
            );
            foreach (var segment in plan.Segments)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    owner.EmitTypedRegister(2, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                    owner.LiteralOperand(((Expr.Literal)segment.Size).Value);
                }
            }

            EmitResult();
            Mark(unchanged);
            EmitOwnedRecordHeap(4, 1);
            EmitResult();

            void EmitResult()
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(2);
            }
        }

        private bool TryEmitBinaryMapBoundary(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable queue, Erlang.Pattern.Literal { Value: Atom waiting }]
                } refill,
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable map, Erlang.Pattern.Variable buffer,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ready }, Erlang.Pattern.Variable index] }
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: MapPattern shape, Value: Expr.Variable source } match,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated, Value: Expr.Map
                            {
                                Base: Expr.Variable original, Fields: [
                                {
                                    Exact: false, Key: Expr.Literal key, Value: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus,
                                        Left: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Plus, Left: Expr.Variable counter, Right: Expr.Variable increment
                                        } add,
                                        Right: Expr.Literal { Value: Integer }
                                    } adjust
                                }
                                    ]
                            }
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable length, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable measured, Right: Expr.Literal { Value: Integer }
                            } subtract
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable returned, Value: Expr.Case choice },
                            Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable changed, Expr.Variable data] }
                        ]
                    }
                }
            ]
                || !DistinctBindings(state, queue) || ReadAtomMapFields(shape) is not [var field] || !field.Key.Equals(key.Value)
                || !DistinctBindings(
                    map,
                    buffer,
                    index,
                    field.Variable,
                    updated,
                    length,
                    returned
                )
                || map.Name != source.Name || original.Name != source.Name || counter.Name != field.Variable.Name
                || increment.Name != index.Name || measured.Name != index.Name || data.Name != returned.Name || changed.Name != updated.Name
                || ReadRefillPlan(function, refill) is not { Delayed: null } loop
                || ReadMeasuredExit(
                    loop.Alternate,
                    queue,
                    state,
                    loop.Lookup
                ) is not { } alternate
                || ReadMeasuredSuffix(
                    choice,
                    buffer,
                    index,
                    length,
                    [map, buffer, index, field.Variable, updated, length, returned]
                ) is not { } binary
                || !HasClosedMapSource(function))
            {
                return false;
            }

            int atom = Label();
            int missing = Label();
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 2);
            EmitProvenTupleTag(
                2,
                ready,
                2,
                failure
            );
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                (field.Key, XRegisterTag, 3)
            );
            owner.EmitTuplePart(2, 1, 2);
            var at = location;
            EmitAccumulatorOperation(
                add,
                4,
                () =>
            {
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
            },
                3,
                ref at
            );
            EmitTypedAdjustment(
                adjust,
                4,
                3,
                3
            );
            EmitMapInstruction(
                false,
                0,
                0,
                4,
                1
            );
            owner.LiteralOperand(field.Key);
            owner.Operand(XRegisterTag, 3);

            // Only successful additions prove that the original index was numeric.
            EmitTypedAdjustment(
                subtract,
                3,
                2,
                3
            );
            EmitTypedAdjustment(
                binary.Amount,
                4,
                2,
                2
            );
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            at = EmitBranchCall(binary.Read, at);
            EmitMeasuredSuffix(binary, tag.Value, at);
            Mark(atom);
            owner.EmitAtomTest(2, waiting.Name, failure);
            var errors = new List<Action>();
            EmitRefillPlan(loop, alternate, errors);
            EmitColumnMatchFailure(
                missing,
                match,
                XRegisterTag,
                0
            );
            foreach (var error in errors)
            {
                error();
            }

            return true;

            void EmitTypedAdjustment(
                Expr.Binary operation,
                int live,
                int register,
                int destination
            )
            {
                EmitAccumulatorOperation(
                    operation,
                    live,
                    () =>
                {
                    owner.EmitTypedRegister(register, NumberTypeBits);
                    owner.LiteralOperand(((Expr.Literal)operation.Right).Value);
                },
                    destination,
                    ref at
                );
            }
        }
    }
}
