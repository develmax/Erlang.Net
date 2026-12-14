using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // When the non-binary alternatives are disjoint from bitstrings,
        // the matcher can own the argument register. Save the initial position
        // before destructuring, including on paths back to func_info.
        private bool TryEmitPositionedScalar(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses.Count < 4
                || function.Clauses.Any(row => !IsWildcard(row.Patterns[2]))
                || function.Clauses[^1] is not
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Atom write }, Erlang.Pattern.Variable value, _],
                    Guard: { } guard, Body: Expr.Bits
                    {
                        Segments: [
                        {
                            Value: Expr.Variable stored,
                            Size: Expr.Literal { Value: Integer width }, Unit: BitSyntaxDefaults.NumericUnit
                        } field]
                    } bits
                }
                || IsWildcard(value) || stored.Name != value.Name || field.Endian != BitByteOrders.Big
                || width.Value <= 0 || width.Value > BitSyntaxDefaults.FloatWidth)
            {
                return false;
            }

            bool floating = field.Type == BitSegmentTypes.Float;
            int scalar = floating ? 1 : 0;
            if (function.Clauses.Count < scalar + 4 || !floating && field.Type != BitSegmentTypes.Integer
                || function.Clauses[scalar] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Literal { Value: Atom read }, BitPattern
                    {
                        Segments: [
                            { Value: Erlang.Pattern.Variable result, Specification: var source }]
                    }, _], Body: Expr.Variable body
                }
                || read.Equals(write) || result.Name != body.Name || IsWildcard(result) || source.Type != field.Type
                || source.Unit != field.Unit || source.Endian != field.Endian || source.Signed != field.Signed
                || source.Size is not Expr.Literal { Value: Integer count } || !count.Equals(width)
                || function.Clauses[scalar + 1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal mode, Erlang.Pattern.Variable argument, _],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, Arguments: [
                        Expr.Tuple { Items: [.., Expr.Variable original] } reason]
                    } raise
                }
                || !read.Equals(mode.Value) || IsWildcard(argument) || argument.Name != original.Name
                || !owner.ResolvesErlangBif(raise) || reason.Items.Count < 2
                || ReadConstantArguments(reason.Items.SkipLast(1)) is not { } prefix)
            {
                return false;
            }

            int size = (int)width.Value;
            var literals = new SortedDictionary<Atom, Term>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses.Skip(scalar + 2).SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal kind, Erlang.Pattern.Literal { Value: Atom key }, _] }
                    || !write.Equals(kind.Value) || !TryFoldSourceConstant(row.Body, out var answer) || !literals.TryAdd(key, answer))
                {
                    return false;
                }
            }

            Action<int>? special = null;
            Action emitGuard;
            long? lower = null;
            long? upper = null;
            if (floating)
            {
                if (!IsUnaryEntryTest(guard, AutoImportNames.IsFloat, value)
                    || PlanMaskedScalar(function.Clauses[0], read, size) is not { } masked)
                {
                    return false;
                }

                special = masked;
                emitGuard = () => EmitProjectionTest(IsFloat, 1, failure);
            }
            else
            {
                if (guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Less or ErlangOperators.LessOrEqual,
                            Left: var low, Right: Expr.Variable x
                        } start,
                        Right: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable y, Right: var high }
                    }
                    || x.Name != value.Name || y.Name != value.Name
                    || !TryFoldSourceConstant(low, out var min) || min is not Integer first
                    || !TryFoldSourceConstant(high, out var max) || max is not Integer last || first.Value >= last.Value)
                {
                    return false;
                }

                lower = SerializedBound(first);
                upper = SerializedBound(last);
                emitGuard = () =>
                {
                    if (start.Operator == ErlangOperators.Less)
                    {
                        owner.Op(IsLess, LabelTag, failure);
                        owner.LiteralOperand(first);
                        owner.Operand(XRegisterTag, 1);
                    }
                    else
                    {
                        owner.Op(IsGreaterOrEqual, LabelTag, failure);
                        owner.Operand(XRegisterTag, 1);
                        owner.LiteralOperand(first);
                    }

                    owner.Op(IsLess, LabelTag, failure);
                    // Even while the first comparison still admits non-numeric
                    // terms, the numeric branch carries a lower bound.
                    owner.EmitTypedRegister(1, AnyTypeBits, lower: lower);
                    owner.LiteralOperand(last);
                };
            }

            EmitPositionedRead(
                read,
                source,
                size,
                special,
                raise,
                prefix,
                () =>
            {
                owner.MoveToX0(XRegisterTag, 4);
                owner.instructions.WriteByte(Return);
            },
                failure
            );
            int numeric = Label();
            var blocks = literals.Reverse().Select(pair => (pair.Key, pair.Value, Entry: literals.Count == 1 ? 0 : Label())).ToArray();
            if (blocks.Length == 1)
            {
                owner.EmitAtomTest(1, blocks[0].Key.Name, numeric);
            }
            else
            {
                owner.EmitMembershipSelect(1, numeric, blocks.Reverse().Select(entry => ((Term)entry.Key, entry.Entry)));
            }

            foreach (var (_, answer, entry) in blocks)
            {
                if (blocks.Length > 1)
                {
                    Mark(entry);
                }

                owner.EmitAtomTest(0, write.Name, failure);
                owner.EmitLiteralReturn(answer);
            }

            Mark(numeric);
            owner.EmitAtomTest(0, write.Name, failure);
            emitGuard();
            int line = bits.PreprocessorLine > 0 ? bits.PreprocessorLine : bits.SourceLine;
            if (line > 0)
            {
                owner.EmitLine(new BeamSourceLocation(bits.PreprocessorFile ?? location.File, line));
            }

            owner.BeginBinaryConstruction(
                0,
                2,
                size,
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
                1,
                floating ? FloatTypeBits : NumberTypeBits,
                lower,
                upper
            );
            owner.LiteralOperand(width);
            owner.instructions.WriteByte(Return);

            return true;

            // beam_types:encode_range writes each small bound independently.
            static long? SerializedBound(Integer limit)
            {
                const long ExclusiveSmallLimit = 1L << 59;

                return limit.Value >= -ExclusiveSmallLimit && limit.Value < ExclusiveSmallLimit ? (long)limit.Value : null;
            }
        }

        private void EmitPositionedRead(
            Atom read,
            BitSegment source,
            int size,
            Action<int>? special,
            Expr.Call raise,
            Term[] prefix,
            Action result,
            int failure
        )
        {
            var count = Term.I(size);
            int alternative = Label();
            int malformed = Label();
            int restore = Label();
            int encode = Label();
            owner.Op(StartBinaryMatch, LabelTag, alternative);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 3);
            EmitCursorPosition(3, 1, 4);
            if (special != null)
            {
                special(restore);
                EmitCursorSeek(3, 1);
                owner.Op(GetBinaryFloat, LabelTag, malformed);
                owner.EmitTypedRegister(3, MatchableTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.LiteralOperand(count);
                owner.Operand(BeamWire.UnsignedTag, source.Unit);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(XRegisterTag, 4);
                EmitBitMatchHeader(
                    3,
                    malformed,
                    2,
                    0,
                    null
                );
            }
            else
            {
                EmitBitMatchHeader(
                    3,
                    malformed,
                    8,
                    size,
                    null
                );
                EmitBitSegment(
                    source,
                    size,
                    4,
                    XRegisterTag,
                    4
                );
            }

            owner.EmitAtomTest(0, read.Name, restore);
            result();
            Mark(malformed);
            owner.EmitAtomTest(0, read.Name, restore);
            EmitCursorRestore(
                3,
                1,
                0,
                4
            );
            EmitScalarError(
                raise,
                prefix,
                0,
                true
            );
            Mark(restore);
            EmitCursorRestore(
                3,
                1,
                1,
                4
            );
            JumpTo(failure);
            Mark(alternative);
            owner.EmitAtomTest(0, read.Name, encode);
            EmitScalarError(
                raise,
                prefix,
                1,
                false
            );
            Mark(encode);
        }

        private void EmitScalarError(
            Expr.Call raise,
            Term[] prefix,
            int input,
            bool emitLine
        )
        {
            EmitOwnedRecordHeap(prefix.Length + 2, input + 1);
            owner.EmitTupleHeader(XRegisterTag, prefix.Length + 1);
            foreach (var item in prefix)
            {
                owner.LiteralOperand(item);
            }

            owner.Operand(XRegisterTag, input);
            if (emitLine)
            {
                owner.EmitCallLine(raise, location);
            }

            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
        }

        private Action<int>? PlanMaskedScalar(Clause row, Atom read, int size)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal mode, BitPattern
                    {
                        Segments: [
                        { Value: Erlang.Pattern.Variable extracted, Specification: { Type: BitSegmentTypes.Integer } initial },
                    var literal, { Value: var discarded, Specification: { Type: BitSegmentTypes.Integer } rest }]
                    }, _],
                    Body: Expr.Call { Arguments: [Expr.Variable input, var yes, var no] } target
                }
                || !read.Equals(mode.Value) || extracted.Name != input.Name || IsWildcard(extracted) || !IsWildcard(discarded)
                || !HasOrdinaryClosedTryTarget(target) || !TryFoldSourceConstant(yes, out var left)
                || !TryFoldSourceConstant(no, out var right) || FixedSize(initial) is not int take
                || FixedSize(literal.Specification) is not int length || FixedSize(rest) is not int skip
                || literal.Specification.Unit != BitSyntaxDefaults.NumericUnit
                || ReadFixedBitEquality(literal, length) is not { } expected || length > MaximumEqualityCommandBits
                || (long)take * initial.Unit + length + (long)skip * rest.Unit != size)
            {
                return null;
            }

            return restore =>
            {
                int next = Label();
                EmitBitMatchHeader(
                    3,
                    next,
                    12,
                    size,
                    null
                );
                EmitBitSegment(
                    initial,
                    take,
                    4,
                    XRegisterTag,
                    4
                );
                EmitFixedBitEquality(length, expected);
                owner.EmitAtomTest(0, read.Name, restore);
                owner.EmitConstant(left, 1);
                owner.EmitConstant(right, 2);
                owner.MoveToX0(XRegisterTag, 4);
                EmitPreparedTail(target, location);
                Mark(next);
            };
        }
    }
}
