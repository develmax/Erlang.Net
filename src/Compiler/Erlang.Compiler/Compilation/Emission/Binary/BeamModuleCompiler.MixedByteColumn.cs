using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Partition a literal column by type before testing its preceding
        // atom columns. For binaries squeeze small groups as in beam_core_to_ssa,
        // then delay the exact end check until a key has selected a group.
        private bool TryEmitMixedByteColumn(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != ByteMatrixContext
                || function.Clauses is not [_, _, _, _, .., { Guard: null, Body: Expr.Call error } last]
                || !HasUnconditionalParameters(last) || !IsConstantErrorCall(error)
                || !TryFoldSourceConstant(error.Arguments[0], out var reason))
            {
                return false;
            }

            var binaries = new SortedDictionary<byte, ByteColumnExit>();
            var integers = new SortedDictionary<byte, ByteColumnExit>();
            byte[]? prefix = null;
            BitSegment? segment = null;
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom mode },
                    Erlang.Pattern.Literal { Value: Atom key }, var operand]
                    } || !TryFoldSourceConstant(clause.Body, out var result))
                {
                    return false;
                }

                if (operand is Erlang.Pattern.Literal { Value: Integer code } && code.Value >= byte.MinValue && code.Value <= byte.MaxValue)
                {
                    if (!Add(
                        integers,
                        (byte)code.Value,
                        mode,
                        key,
                        result
                    ))
                    {
                        return false;
                    }
                }
                else if (operand is BitPattern bits && ReadBinaryLiteral(operand) is { Length: > 1 } bytes
                    && bytes.Length <= 1 + MaximumEqualityCommandBits / ByteMatrixWidth)
                {
                    prefix ??= bytes[..^1];
                    segment ??= bits.Segments[^1].Specification;
                    if (!bytes.AsSpan(0, bytes.Length - 1).SequenceEqual(prefix) || !Add(
                        binaries,
                        bytes[^1],
                        mode,
                        key,
                        result
                    ))
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            if (prefix is null || segment is null || binaries.Count < 2 || integers.Count < 2)
            {
                return false;
            }

            var byteRows = Plan(binaries);
            int scalar = Label();
            var numberRows = Plan(integers);
            int reject = Label();
            int length = prefix.Length + 1;
            int offset = 0;
            if (binaries.Values.Sum(exit => exit.Keys.Count) >= FirstUnsqueezedClauseCount)
            {
                offset = prefix.Length;
            }
            else
            {
                // All alternatives have the same prefix and differ in the final byte.
                while (offset + SqueezedByteCount(length - offset) < length)
                {
                    offset += SqueezedByteCount(length - offset);
                }
            }

            int keyBytes = length - offset;
            int prefixBits = offset * ByteMatrixWidth;
            int high = ReadUnaryBinaryKey(prefix, offset, keyBytes - 1) << ByteMatrixWidth;
            owner.Op(StartBinaryMatch, LabelTag, scalar);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.Operand(XRegisterTag, ByteMatrixContext);
            EmitBitMatchHeader(
                ByteMatrixContext,
                reject,
                offset == 0 ? 9 : 13,
                length * ByteMatrixWidth,
                BitSyntaxDefaults.BitStringUnit
            );
            if (offset > 0)
            {
                EmitFixedBitEquality(prefixBits, ReadUnaryBinaryKey(prefix, 0, offset));
            }

            EmitBitSegment(
                segment,
                keyBytes * ByteMatrixWidth,
                ByteMatrixContext + 1,
                XRegisterTag,
                2
            );
            EmitBinaryKeyTable(
                byteRows.Select(row => (high | row.Key, row.Start)).ToArray(),
                keyBytes,
                2,
                reject
            );
            Dispatch(byteRows, true);
            Mark(scalar);
            owner.Op(SelectValue, XRegisterTag, 2);
            owner.Operand(LabelTag, reject);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, numberRows.Length * 2);
            foreach (var row in numberRows.Reverse())
            {
                owner.LiteralOperand(Term.I(row.Key));
                owner.Operand(LabelTag, row.Start);
            }

            Dispatch(numberRows, false);
            Mark(reject);
            owner.EmitConstant(reason, 0);
            EmitPreparedTail(error, location);

            return true;

            static bool Add(
                SortedDictionary<byte, ByteColumnExit> groups,
                byte code,
                Atom mode,
                Atom key,
                Term result
            )
            {
                if (!groups.TryGetValue(code, out var exit))
                {
                    exit = new(mode, result, new SortedSet<Atom>(AtomDispatchOrder));
                    groups.Add(code, exit);
                }

                return exit.Mode.Equals(mode) && TermOrder.Compare(exit.Result, result, exact: true) == 0 && exit.Keys.Add(key);
            }

            (byte Key, ByteColumnExit Exit, int Start, int Shared)[] Plan(SortedDictionary<byte, ByteColumnExit> groups) =>
                groups.Reverse().Select(pair => (pair.Key, pair.Value, Label(), pair.Value.Keys.Count > 1 ? Label() : 0)).ToArray();

            void Dispatch((byte Key, ByteColumnExit Exit, int Start, int Shared)[] rows, bool binary)
            {
                foreach (var (_, exit, start, shared) in rows)
                {
                    Mark(start);
                    if (binary)
                    {
                        EmitBitMatchHeader(
                            ByteMatrixContext,
                            reject,
                            2,
                            0,
                            null
                        );
                    }

                    owner.EmitAtomTest(0, exit.Mode.Name, reject);
                    if (exit.Keys.Count == 1)
                    {
                        owner.EmitAtomTest(1, exit.Keys.Single().Name, reject);
                    }
                    else
                    {
                        EmitAtomMatrixSelection(1, reject, exit.Keys.Select(key => (key, shared)));
                        Mark(shared);
                    }

                    owner.EmitLiteralReturn(exit.Result);
                }
            }
        }

        private sealed record ByteColumnExit(Atom Mode, Term Result, SortedSet<Atom> Keys);
    }
}
