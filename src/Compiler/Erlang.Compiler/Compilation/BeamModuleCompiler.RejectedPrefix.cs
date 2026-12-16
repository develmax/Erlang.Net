using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRejectedPrefix(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable bytes, Value: Expr.Call encode },
                        Expr.Case
                        {
                            Value: Expr.Variable selected, Clauses: [
                            { Guard: null, Patterns: [BitPattern pattern], Body: Expr.Call { Arguments: [Expr.Literal reason] } fail },
                            { Guard: null, Patterns: [var skip], Body: Expr.Literal }]
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable result, Erlang.Pattern.Variable rest] },
                            Value: Expr.Call decode
                        } pair,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Value: Expr.Call complete
                        } assertion,
                        Expr.Variable returned
                    ]
                    }
                }] || !DistinctBindings(
                    input,
                    bytes,
                    result,
                    rest
                ) || bytes.Name != selected.Name || result.Name != returned.Name
                || !IsWildcard(skip) || !MatchesVariables(encode.Arguments, input) || !MatchesVariables(decode.Arguments, bytes)
                || !MatchesVariables(complete.Arguments, rest)
                || !TryResolveOrdinaryCallTarget(encode, out _) || !TryResolveOrdinaryCallTarget(decode, out _)
                || !TryResolveOrdinaryCallTarget(complete, out _)
                || fail.Function is not (AutoImportNames.Throw or AutoImportNames.Error or AutoImportNames.Exit)
                || !owner.ResolvesErlangBif(fail) || fail.DynamicRemote
                || pattern.Segments is not [
                { Value: Erlang.Pattern.Literal { Value: Integer scalar }, Specification: { Type: BitSegmentTypes.Utf8, Size: null } },
                { Value: var unused, Specification: { Type: BitSegmentTypes.Utf8, Size: null } },
                { Value: var tail, Specification: { Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit } }]
                || !IsWildcard(unused) || !IsWildcard(tail) || scalar.Value < 0 || scalar.Value > int.MaxValue
                || !System.Text.Rune.TryCreate((int)scalar.Value, out var rune))
            {
                return false;
            }

            // Fuse the literal code point into the first equality command.
            // A discarded UTF segment must still decode successfully and
            // advance the cursor by the complete scalar, including continuations.
            Span<byte> buffer = stackalloc byte[rune.Utf8SequenceLength];
            int count = rune.EncodeToUtf8(buffer);
            int width = count * BitSyntaxDefaults.BinaryUnit;
            int next = Label();
            int badFlag = Label();
            int badPair = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(encode, location);
            EmitBitMatchStart(1, next);
            int comparisons = (width + MaximumEqualityCommandBits - 1) / MaximumEqualityCommandBits;
            EmitBitMatchHeader(
                1,
                next,
                3 + 4 * comparisons,
                width,
                1
            );
            EmitFixedBitEquality(width, new System.Numerics.BigInteger(buffer[..count], isUnsigned: true, isBigEndian: true));
            owner.Op(SkipBinaryUtf8, LabelTag, next);
            owner.EmitMatchContext(1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 0);
            EmitBitMatchHeader(
                1,
                next,
                3,
                0,
                BitSyntaxDefaults.BinaryUnit
            );
            owner.EmitConstant(reason.Value, 0);
            EmitBranchTail(fail, 1, at);
            Mark(next);
            at = EmitBranchCall(decode, at);
            EmitTupleArityGuard(0, 2, badPair);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 1, 0);
            at = EmitBranchCall(complete, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, badFlag);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(badFlag);
            owner.EmitCallLine(complete with { SourceLine = assertion.SourceLine, PreprocessorFile = assertion.PreprocessorFile }, at);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(badPair);
            owner.EmitLine(pair.SourceLine == 0 ? location : new BeamSourceLocation(pair.PreprocessorFile ?? location.File, pair.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
