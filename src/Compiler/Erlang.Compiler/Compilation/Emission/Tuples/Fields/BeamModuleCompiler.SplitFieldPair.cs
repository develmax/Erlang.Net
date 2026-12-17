using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful fixed-width construction establishes a binary.
        // Keep the badmatch edge for the extraction and save only the
        // remaining field across the first conversion.
        private bool TryEmitSplitFieldPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Less, Left: Expr.Variable checkedValue,
                        Right: Expr.Literal { Value: Integer upper }
                    },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: BitPattern
                            {
                                Segments: [
                                { Value: Erlang.Pattern.Variable a } left, { Value: Erlang.Pattern.Variable b } right]
                            },
                            Value: Expr.Bits
                            {
                                Segments: [
                                {
                                    Value: Expr.Variable stored, Type: BitSegmentTypes.Integer,
                                    Endian: BitByteOrders.Big, Unit: BitSyntaxDefaults.NumericUnit
                                } field]
                            } bits
                        },
                        Expr.Tuple { Items: [Expr.Call first, Expr.Call second] }]
                    }
                }]
                || !DistinctBindings(input, a, b) || input.Name != checkedValue.Name || input.Name != stored.Name
                || !MatchesVariables(first.Arguments, a) || !MatchesVariables(second.Arguments, b)
                || !BindColumnCall(ref first) || !BindColumnCall(ref second)
                || !UnsignedPart(left.Specification, out int high) || !UnsignedPart(right.Specification, out int low)
                || !UnsignedPart(field, out int width) || high + low != width
                || !ReadClosedNumberBounds(function, out long minimum, out long maximum) || maximum >= upper.Value)
            {
                return false;
            }

            int bad = Label();
            var at = location;
            owner.EmitArithmeticLine(bits.SourceLine, ref at);
            var assertion = at;
            owner.BeginBinaryConstruction(
                0,
                1,
                width,
                0,
                1
            );
            owner.EmitBinarySegmentPrefix(
                field.Type,
                1,
                field.Unit,
                field.Endian
            );
            owner.EmitTypedRegister(
                0,
                NumberTypeBits,
                minimum,
                maximum
            );
            owner.LiteralOperand(Term.I(width));
            EmitBitMatchStart(1, bad, true);
            EmitBitMatchHeader(
                1,
                bad,
                14,
                width,
                null
            );
            EmitBitSegment(
                left.Specification,
                high,
                2,
                XRegisterTag,
                2
            );
            EmitBitSegment(
                right.Specification,
                low,
                3,
                XRegisterTag,
                3
            );
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(first, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(second, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(bad);
            owner.EmitLine(assertion);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private static bool UnsignedPart(BitSegment segment, out int width)
        {
            width = FixedSize(segment) ?? 0;

            return segment is
            {
                Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit,
                Endian: BitByteOrders.Big, Signed: false
            }
                && width > 0 && width <= BeamBinaryExtractRangeLimits.MaximumInferredSegmentBits;
        }

        private bool ReadClosedNumberBounds(FunctionDefinition function, out long minimum, out long maximum)
        {
            long low = long.MaxValue;
            long high = long.MinValue;
            bool safe = HasOnlyLocalCalls(function, 1, FromGuard);
            minimum = low;
            maximum = high;

            return safe;

            bool FromGuard(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments is not [Expr.Variable input])
                {
                    return false;
                }

                foreach (var row in caller.Clauses)
                {
                    if (row is not
                        {
                            Guard: { } guard, Body: Expr.Sequence
                            { Items: [Expr.Match { Value: var producer }, ..] }
                        }
                        || !ReferenceEquals(call, producer) || !row.Patterns.SelectMany(Semantics.Variables).Contains(input.Name)
                        || ReadConjuncts(guard) is not [var start, var end, ..]
                        || ReadInclusiveListIntegerBound(start, input.Name, true) is not long lower
                        || ReadInclusiveListIntegerBound(end, input.Name, false) is not long upper
                        || lower > upper || lower < BeamBinaryExtractRangeLimits.MinimumEncodedInteger
                        || upper > BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
                    {
                        continue;
                    }

                    low = Math.Min(low, lower);
                    high = Math.Max(high, upper);

                    return true;
                }

                return false;
            }
        }

        // After an inclusive prefix of a closed integer range has been
        // consumed, a complete table may use its first key as the default.
        private bool TryEmitBoundedOffsetTable(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.Clauses.Count < 4
                || function.Clauses[0] is not
                {
                    Patterns: [Erlang.Pattern.Variable field], Guard: { } guard,
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable value,
                        Right: Expr.Literal { Value: Integer offset }
                    } add
                }
                || IsWildcard(field) || field.Name != value.Name || ReadConjuncts(guard) is not [var start, var end]
                || ReadInclusiveListIntegerBound(start, field.Name, true) != 0
                || ReadInclusiveListIntegerBound(end, field.Name, false) is not long split || split < 0
                || split >= BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || offset.Value < BeamBinaryExtractRangeLimits.MinimumEncodedInteger
                || offset.Value + split > BeamBinaryExtractRangeLimits.MaximumEncodedInteger)
            {
                return false;
            }

            var answers = new SortedDictionary<long, Term>();
            foreach (var row in function.Clauses.Skip(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer key }] }
                    || key.Value <= split || key.Value > split + function.Clauses.Count - 1
                    || !TryFoldSourceConstant(row.Body, out var result) || !answers.TryAdd((long)key.Value, result))
                {
                    return false;
                }
            }

            long upper = answers.Last().Key;
            if (!HasOnlyLocalCalls(function, 1, FromUnsignedPart))
            {
                return false;
            }

            int alternatives = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, alternatives);
            owner.LiteralOperand(Term.I(split));
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                upper
            );
            var at = location;
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                split
            );
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(alternatives);
            var table = answers.Reverse().Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            owner.EmitMembershipSelect(
                0,
                table[^1].Entry,
                table.SkipLast(1).Reverse()
                .Select(entry => ((Term)Term.I(entry.Key), entry.Entry)),
                IntegerTypeBits,
                (split + 1, upper)
            );
            foreach (var (_, result, block) in table)
            {
                Mark(block);
                owner.EmitLiteralReturn(result);
            }

            return true;

            bool FromUnsignedPart(FunctionDefinition caller, Expr.Call call) =>
                call.Arguments is [Expr.Variable input] && caller.Clauses.Any(clause =>
                    clause.Body is Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: BitPattern bits }, Expr.Tuple product]
                    }
                    && product.Items.Any(item => ReferenceEquals(item, call))
                    && bits.Segments.Any(part => part.Value is Erlang.Pattern.Variable name
                        && name.Name == input.Name && !IsWildcard(name)
                        && UnsignedPart(part.Specification, out int width)
                        && (System.Numerics.BigInteger.One << width) - 1 == upper));
        }
    }
}
