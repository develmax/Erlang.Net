using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Forward an alias only once the entire byte prefix has matched.
        // A constructor assertion may use the no-fail start only when the
        // selected mode of the local producer always returns a binary.
        private bool TryEmitBinaryAliasForward(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom write },
                    Erlang.Pattern.Literal { Value: Atom zero }, var any], Body: var seed
                },
                {
                    Guard: null, Patterns: [AliasPattern first, Erlang.Pattern.Variable input, Erlang.Pattern.Variable a],
                    Body: Expr.Match { Pattern: var pattern, Value: Expr.Call produce } check
                },
                { Guard: null, Patterns: [AliasPattern second, AliasPattern alias, Erlang.Pattern.Variable b], Body: Expr.Call forward },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom read }, Erlang.Pattern.Variable bad, var skip],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, Arguments: [
                        Expr.Tuple { Items: [.., Expr.Variable original] } reason]
                    } raise
                }]
                || !IsWildcard(any) || !IsWildcard(skip) || IsWildcard(bad) || bad.Name != original.Name
                || CompareAtoms(read, write) >= 0 || !TryFoldSourceConstant(seed, out var special)
                || !TryReadPatternAlias(first, out var selected, out var key) || key is not Erlang.Pattern.Literal left
                || !TryReadPatternAlias(second, out var mode, out var tag) || tag is not Erlang.Pattern.Literal right
                || !left.Value.Equals(write) || !right.Value.Equals(read)
                || !TryReadPatternAlias(alias, out var data, out var shape) || Prefix(shape) is not int minimum
                || Prefix(pattern) is not int required || !DistinctBindings(selected, input, a) || !DistinctBindings(mode, data, b)
                || !HasOrdinaryClosedTryTarget(produce) || !MatchesVariables(
                    produce.Arguments,
                    selected,
                    input,
                    a
                )
                || !HasOrdinaryClosedTryTarget(forward) || !MatchesVariables(
                    forward.Arguments,
                    mode,
                    data,
                    b
                )
                || !owner.ResolvesErlangBif(raise) || reason.Items.Count < 2
                || ReadConstantArguments(reason.Items.SkipLast(1)) is not { } prefix
                || !ProvesBinaryMode(localFunctions[(produce.Function, 3)], write))
            {
                return false;
            }

            int decoding = Label();
            int encoding = Label();
            int ordinary = Label();
            int invalid = Label();
            int rejected = Label();
            owner.EmitMembershipSelect(0, failure, [(read, decoding), (write, encoding)]);
            Mark(encoding);
            owner.EmitAtomTest(1, zero.Name, ordinary);
            owner.EmitLiteralReturn(special);
            Mark(ordinary);
            EmitFrameAllocation(3, 0);
            owner.EmitConstant(write, 0);
            EmitBranchCall(produce, location);
            EmitBitMatchStart(1, rejected, true);
            Match(
                1,
                rejected,
                required,
                BitSyntaxDefaults.BitStringUnit
            );
            owner.EmitFrameReturn(0);
            Mark(decoding);
            owner.Op(StartBinaryMatch, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 0);
            Match(
                0,
                invalid,
                minimum,
                BitSyntaxDefaults.BinaryUnit
            );
            owner.EmitConstant(read, 0);
            EmitPreparedTail(forward, location);
            Mark(invalid);
            EmitScalarError(
                raise,
                prefix,
                1,
                true
            );
            EmitBinaryDetailBadMatch(rejected, check, produce);

            return true;

            static int? Prefix(Pattern pattern)
            {
                if (pattern is not BitPattern { Segments: [.., { Value: var ignored, Specification: var rest }] parts }
                    || parts.Count < 2 || !IsWildcard(ignored) || !HasBinaryRemainder(rest)
                    || parts.SkipLast(1).Any(segment => !IsWildcard(segment.Value) || !IsByte(segment.Specification)))
                {
                    return null;
                }

                return (parts.Count - 1) * BitSyntaxDefaults.BinaryUnit;
            }

            void Match(
                int context,
                int miss,
                int bits,
                int unit
            )
            {
                EmitBitMatchHeader(
                    context,
                    miss,
                    5,
                    bits,
                    unit
                );
                owner.Operand(AtomTag, owner.Intern(SkipBits));
                owner.Operand(BeamWire.UnsignedTag, bits);
            }
        }

        private bool ProvesBinaryMode(FunctionDefinition target, Atom selected)
        {
            bool possible = false;
            foreach (var row in target.Clauses)
            {
                if (row.Patterns[0] is Erlang.Pattern.Literal literal && !literal.Value.Equals(selected))
                {
                    continue;
                }

                if (row.Body is Expr.Bits or Expr.Literal { Value: BitString { IsBinary: true } })
                {
                    if (!TryFoldSourceConstant(row.Body, out var result) || result is not BitString { IsBinary: true })
                    {
                        return false;
                    }
                }
                else if (row.Body is not Expr.Call
                {
                    Function: AutoImportNames.IolistToBinary or AutoImportNames.ListToBinary,
                    Arguments.Count: 1
                } call || !owner.ResolvesErlangBif(call))
                {
                    return false;
                }

                possible = true;
            }

            return possible;
        }
    }
}
