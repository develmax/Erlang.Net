using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MeasuredPrefixRow(
            BitPatternSegment[] Fields,
            int KeyIndex,
            long? Limit,
            bool Indirect,
            Integer? Constant,
            PackedCursorField Join
        );

        private sealed record MeasuredPrefixGroup(MeasuredPrefixRow Short, MeasuredPrefixRow Open, MeasuredPrefixRow Long);

        private sealed record MeasuredPrefixEnd(
            BitPatternSegment[] Fields,
            PackedCursorField? Partial,
            Expr.Call? Seed,
            FunctionDefinition? Loop,
            Expr.Call Measure,
            Expr.Match Split,
            PackedCursorField Join
        );

        private sealed record MeasuredPrefixDispatch(
            List<MeasuredPrefixGroup> Groups,
            MeasuredPrefixEnd Extended,
            MeasuredPrefixEnd Fallback
        );

        private static bool IsSizedCursorSegment(BitPatternSegment segment, string type, string name) =>
            segment.Specification is
            {
                Type: var kind, Unit: BitSyntaxDefaults.BinaryUnit, Size: Expr.Variable size, IsStringLiteral: false,
                Signed: false, Endian: BitByteOrders.Big
            } && kind == type && name == size.Name;

        private static bool ReadCursorFields(BitPatternSegment[] fields, HashSet<string> names)
        {
            int literalWidth = 0;
            foreach (var field in fields)
            {
                if (ReadCursorBitWidth(field) is not int width)
                {
                    return false;
                }

                if (field.Value is Erlang.Pattern.Variable capture)
                {
                    if (!BindOnce(names, capture))
                    {
                        return false;
                    }

                    literalWidth = 0;
                }
                else if (ReadFixedBitEquality(field, width) is null || (literalWidth += width) > MaximumEqualityCommandBits)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool SameCursorPrefix(MeasuredPrefixRow first, MeasuredPrefixRow other) =>
            first.KeyIndex == other.KeyIndex
                && Enumerable.Range(0, first.KeyIndex + 1).All(i =>
                    ReadCursorBitWidth(first.Fields[i]) == ReadCursorBitWidth(other.Fields[i])
                    && (i == 1 || first.Fields[i].Value is Erlang.Pattern.Variable && other.Fields[i].Value is Erlang.Pattern.Variable
                        || first.Fields[i].Value is Erlang.Pattern.Literal a && other.Fields[i].Value is Erlang.Pattern.Literal b
                        && a.Value.Equals(b.Value)));

        private static MeasuredPrefixRow? ReadMeasuredPrefixRow(Clause row, bool open, bool indirect)
        {
            if (row.Patterns is not [BitPattern { Segments: var segments }]
                || segments.Count < 5 || ReadCursorByteTail(segments[^1]) is not { } tail
                || row.Body is not Expr.Tuple { Items: [var form, var combined, Expr.Variable body, var rest] })
            {
                return null;
            }

            int count = segments.Count - 1;
            var names = new HashSet<string>(StringComparer.Ordinal) { tail.Name };
            Integer? constant = null;
            if (open)
            {
                if (indirect || body.Name != tail.Name
                    || !(rest is Expr.Bits { Segments.Count: 0 } || rest is Expr.Literal empty && empty.Value.Equals(new BitString([])))
                    || segments[1].Value is not Erlang.Pattern.Literal || form is not Expr.Literal { Value: Integer result })
                {
                    return null;
                }

                constant = result;
            }
            else
            {
                if (segments[1].Value is not Erlang.Pattern.Variable flag || form is not Expr.Variable returned
                    || flag.Name != returned.Name || rest is not Expr.Variable suffix || suffix.Name != tail.Name
                    || segments[--count].Value is not Erlang.Pattern.Variable value || value.Name != body.Name
                    || !BindOnce(names, value)
                    || segments[count].Specification.Size is not Expr.Variable length
                    || !IsSizedCursorSegment(segments[count], BitSegmentTypes.Binary, length.Name))
                {
                    return null;
                }

                if (indirect)
                {
                    if (segments[--count].Value is not Erlang.Pattern.Variable size || size.Name != length.Name
                        || !BindOnce(names, size) || segments[count].Specification.Size is not Expr.Variable bytes
                        || !IsSizedCursorSegment(segments[count], BitSegmentTypes.Integer, bytes.Name))
                    {
                        return null;
                    }

                    length = bytes;
                }

                if (segments[count - 1].Value is not Erlang.Pattern.Variable measured || measured.Name != length.Name)
                {
                    return null;
                }
            }

            var fields = segments.Take(count).ToArray();
            if (fields.Length < 3 || !ReadCursorFields(fields, names)
                || fields[0].Value is not Erlang.Pattern.Variable high)
            {
                return null;
            }

            int keyIndex = Array.FindIndex(fields, 2, s => s.Value is Erlang.Pattern.Variable);
            if (keyIndex < 2 || fields[keyIndex].Value is not Erlang.Pattern.Variable low
                || fields.Skip(keyIndex + 1).Count(s => s.Value is Erlang.Pattern.Variable) != (open ? 0 : 1)
                || ReadPackedCursorField(combined, high.Name, low.Name) is not { } packed)
            {
                return null;
            }

            long? limit = ReadCursorGuard(row.Guard, low.Name);
            if (row.Guard is not null && (limit is null || limit > CursorBitMask(ReadCursorBitWidth(fields[keyIndex])!.Value)))
            {
                return null;
            }

            return new(
                fields,
                keyIndex,
                limit,
                indirect,
                constant,
                packed
            );
        }

        private MeasuredPrefixEnd? ReadMeasuredPrefixEnd(Clause row, bool forwarded)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns: [BitPattern { Segments: var segments }],
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match assignment,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable size, Erlang.Pattern.Variable remaining] },
                            Value: Expr.Call { Arguments: [Expr.Variable source] } measure
                        },
                            Expr.Match
                        {
                            Pattern: BitPattern { Segments: [var part, var rest] }, Value: Expr.Variable bytes
                        } split,
                            Expr.Tuple { Items: [Expr.Variable flag, var combined, Expr.Variable payload, Expr.Variable end] }
                        ]
                    }
                }
                || segments.Count < 4 || ReadCursorByteTail(segments[^1]) is not { } suffix
                || !HasOrdinaryClosedTryTarget(measure) || ReadBinaryLengthPrefix(localFunctions[(measure.Function, 1)]) is null
                || segments[0].Value is not Erlang.Pattern.Variable high || segments[1].Value is not Erlang.Pattern.Variable form
                || flag.Name != form.Name || bytes.Name != remaining.Name || part.Value is not Erlang.Pattern.Variable value
                || !IsSizedCursorSegment(part, BitSegmentTypes.Binary, size.Name)
                || ReadCursorByteTail(rest) is not { } tail || payload.Name != value.Name || end.Name != tail.Name)
            {
                return null;
            }

            var fields = segments.Take(segments.Count - 1).ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!ReadCursorFields(fields, names) || !BindOnce(
                names,
                suffix,
                size,
                remaining,
                value,
                tail
            ))
            {
                return null;
            }

            Expr.Call? seed = null;
            FunctionDefinition? loop = null;
            PackedCursorField? partial = null;
            string name;
            if (forwarded)
            {
                if (fields.Skip(2).Any(s => s.Value is not Erlang.Pattern.Literal)
                    || assignment is not
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable result, Erlang.Pattern.Variable next] },
                        Value: Expr.Call { Arguments: [Expr.Variable input] } call
                    } || !BindOnce(names, result, next) || input.Name != suffix.Name || source.Name != next.Name
                    || !HasOrdinaryClosedTryTarget(call)
                    || ReadCountedCursorSeed(localFunctions[(call.Function, 1)]) is not { } target
                    || ReadCountedCursorFold(target) is null || target.IsInlineFailure)
                {
                    return null;
                }

                name = result.Name;
                seed = call;
                loop = target;
            }
            else
            {
                if (assignment.Pattern is not Erlang.Pattern.Variable result || !BindOnce(names, result)
                    || source.Name != suffix.Name || fields.Length < 5
                    || fields[^1].Value is not Erlang.Pattern.Variable last)
                {
                    return null;
                }

                int before = Array.FindIndex(fields, 2, s => s.Value is Erlang.Pattern.Variable);
                if (before < 3 || before == fields.Length - 1 || fields[before].Value is not Erlang.Pattern.Variable first
                    || fields.Skip(before + 1).Count(s => s.Value is Erlang.Pattern.Variable) != 1
                    || ReadPackedCursorField(assignment.Value, first.Name, last.Name) is not { } pack)
                {
                    return null;
                }

                name = result.Name;
                partial = pack;
            }

            return ReadPackedCursorField(combined, high.Name, name) is { } join
                ? new(
                    fields,
                    partial,
                    seed,
                    loop,
                    measure,
                    split,
                    join
                ) : null;
        }

        private MeasuredPrefixDispatch? ReadMeasuredPrefixDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity != 1 || function.Clauses.Count < 2 || (function.Clauses.Count - 2) % 3 != 0
                || function.Clauses[0].Patterns is not [BitPattern]
                || ReadMeasuredPrefixEnd(function.Clauses[^2], false) is not { } extended
                || ReadMeasuredPrefixEnd(function.Clauses[^1], true) is not { } forwarded
                || !HasBinaryLocalArgument(localFunctions[(extended.Measure.Function, 1)], null, trackBinaryPairResults: true))
            {
                return null;
            }

            int shared = forwarded.Fields.Length;
            if (extended.Fields.Length <= shared + 2 || extended.Fields[shared].Value is not Erlang.Pattern.Literal
                || Enumerable.Range(0, shared).Any(i =>
                    ReadCursorBitWidth(extended.Fields[i]) != ReadCursorBitWidth(forwarded.Fields[i])
                    || i >= 2 && !(extended.Fields[i].Value is Erlang.Pattern.Literal a
                        && forwarded.Fields[i].Value is Erlang.Pattern.Literal b && a.Value.Equals(b.Value))))
            {
                return null;
            }

            var groups = new List<MeasuredPrefixGroup>();
            for (int start = 0; start < function.Clauses.Count - 2; start += 3)
            {
                if (ReadMeasuredPrefixRow(function.Clauses[start], false, false) is not { } direct
                    || ReadMeasuredPrefixRow(function.Clauses[start + 1], true, false) is not { } open
                    || ReadMeasuredPrefixRow(function.Clauses[start + 2], false, true) is not { } indirect
                    || !SameCursorPrefix(direct, open) || !SameCursorPrefix(direct, indirect)
                    || ReadCursorBitWidth(direct.Fields[0]) != ReadCursorBitWidth(forwarded.Fields[0]))
                {
                    return null;
                }

                groups.Add(new(direct, open, indirect));
            }

            return new(groups, extended, forwarded);
        }

        private bool IsMeasuredPrefixDispatch(FunctionDefinition function) =>
            ReadMeasuredPrefixDispatch(function)?.Fallback.Loop is { } loop
                && ReadCountedCursorFold(loop) is { } fold && HasCountedCursorInputs(loop, fold.More);
    }
}
