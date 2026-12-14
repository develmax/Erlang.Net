using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void StartRetainedMatch(int reject)
        {
            EmitBitMatchStart(1, reject);
            owner.Op(GetBinaryPosition, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
        }

        private void RestoreRetainedMatch()
        {
            owner.Op(SetBinaryPosition, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetBinaryTail, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
        }

        private bool TryEmitRetainedBinaryPrefix(FunctionDefinition function)
        {
            const int maximumEnsuredStringBits = 64;
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple row], Tail: null }, Value: Expr.Call read
                        } match,
                                Expr.Variable result]
                    }
                },
                { Guard: { } guard, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable identity }
                ]
                || !TryReadPatternAlias(alias, out var source, out var shape)
                || shape is not BitPattern { Segments: [.., var last] } bits
                || ReadBinaryTailBinding(last) is not { } ignored || !IsEffectWildcard(ignored)
                || ReadBinaryLiteral(bits with { Segments = bits.Segments.SkipLast(1).ToArray() }) is not { } prefix
                || prefix.Length <= maximumEnsuredStringBits / BitSyntaxDefaults.BinaryUnit
                || !DistinctBindings(source) || !DistinctBindings(fallback) || fallback.Name != identity.Name
                || !IsDirectStateBif(guard, AutoImportNames.IsBinary, fallback.Name)
                || !MatchesVariables(read.Arguments, source) || !TryResolveOrdinaryCallTarget(read, out var module)
                || !HasTupleTag(row, out var tag))
            {
                return false;
            }

            int projected = -1;
            var names = new HashSet<string>(StringComparer.Ordinal) { source.Name };
            var literals = new List<(int Field, Term Value)>();
            for (int i = 1; i < row.Items.Count; i++)
            {
                if (IsEffectWildcard(row.Items[i]))
                {
                    continue;
                }

                if (row.Items[i] is Erlang.Pattern.Literal literal)
                {
                    literals.Add((i, literal.Value));
                }
                else if (row.Items[i] is Erlang.Pattern.Variable field && BindOnce(names, field))
                {
                    if (field.Name == result.Name)
                    {
                        projected = i;
                    }
                }
                else
                {
                    return false;
                }
            }

            if (projected < 0)
            {
                return false;
            }

            int entryFailure = owner.nextLabel - 2;
            int retry = Label();
            int other = Label();
            int bad = Label();
            StartRetainedMatch(other);
            owner.EmitBinaryString(prefix, retry, 1);
            EmitBitMatchHeader(
                1,
                retry,
                3,
                0,
                BitSyntaxDefaults.BinaryUnit
            );
            EmitFrameAllocation(2, 0);
            RestoreRetainedMatch();
            var at = EmitBranchCall(read with { Module = module }, location);
            owner.EmitNonemptyList(0, bad);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                1,
                tag,
                row.Items.Count
            );
            foreach (var literal in literals)
            {
                owner.EmitTuplePart(1, literal.Field, 3);
                owner.Op(ExactEqualTest, LabelTag, bad);
                owner.Operand(XRegisterTag, 3);
                owner.LiteralOperand(literal.Value);
            }

            owner.EmitNilTest(XRegisterTag, 2, bad);
            owner.EmitTuplePart(1, projected, 0);
            owner.EmitFrameReturn(0);
            Mark(retry);
            RestoreRetainedMatch();
            owner.Op(IsBinary, LabelTag, entryFailure);
            owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BitStringUnit);
            owner.instructions.WriteByte(Return);
            Mark(other);
            owner.Op(IsBinary, LabelTag, entryFailure);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitRecurringBinarySegment(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [BitPattern { Segments: [var exact] }],
                    Body: Expr.List { Items: [Expr.Variable single], Tail: null }
                },
                {
                    Guard: null,
                    Patterns: [BitPattern { Segments: [var part, var remainder] }],
                    Body: Expr.List
                    {
                        Items: [Expr.Variable first, ..],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } next
                    } cons
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.List { Items: [Expr.Variable all], Tail: null }
                }
                ]
                || !DistinctBindings(input) || input.Name != all.Name
                || exact.Value is not Erlang.Pattern.Variable value || !DistinctBindings(value) || value.Name != single.Name
                || part.Value is not Erlang.Pattern.Variable chunk || first.Name != chunk.Name
                || ReadBinaryTailBinding(remainder) is not { } rest || !DistinctBindings(chunk, rest)
                || !MatchesVariables(next.Arguments, rest) || next.Function != function.Name
                || !entries.TryGetValue((function.Name, 1), out int entry)
                || exact.Specification is not { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit }
                || part.Specification is not { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit }
                || FixedSize(exact.Specification) is not int size || size <= 0 || size > int.MaxValue / BitSyntaxDefaults.BinaryUnit
                || FixedSize(part.Specification) != size || ReadConstantArguments(cons.Items.Skip(1)) is not { } separators)
            {
                return false;
            }

            int more = Label();
            int restore = Label();
            int other = Label();
            StartRetainedMatch(other);
            EmitBitMatchHeader(
                1,
                restore,
                9,
                size * BitSyntaxDefaults.BinaryUnit,
                BitSyntaxDefaults.BitStringUnit
            );
            EmitBitSegment(
                part.Specification,
                size,
                2,
                XRegisterTag,
                2
            );
            EmitBitMatchHeader(
                1,
                more,
                2,
                0,
                null
            );
            Singleton(2, 3);
            Mark(more);
            // The fixed segment is shared. Passing the current match context
            // is valid only for the direct recursive edge and aligned tail.
            EmitBitMatchHeader(
                1,
                restore,
                3,
                0,
                BitSyntaxDefaults.BinaryUnit
            );
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitCallLine(next, location);
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap((separators.Length + 1) * ConsHeapWords, 1);
            for (int i = separators.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(separators[i]), 0, 0);
            }

            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(restore);
            RestoreRetainedMatch();
            Singleton(0, 1);
            Mark(other);
            Singleton(0, 1);

            return true;

            void Singleton(int register, int live)
            {
                EmitOwnedRecordHeap(ConsHeapWords, live);
                EmitBranchCons(() => owner.Operand(XRegisterTag, register), null, 0);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
