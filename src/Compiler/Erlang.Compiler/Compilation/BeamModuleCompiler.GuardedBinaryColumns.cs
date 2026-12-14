using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSparseBinaryReturn(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Bits
                    {
                        Segments: [
                            {
                                Type: BitSegmentTypes.Integer, Endian: BitByteOrders.Big,
                                Value: Expr.Literal { Value: Integer }, Size: Expr.Literal { Value: Integer size }
                            }]
                    } bits
                } first,
                { Guard: null, Body: Expr.Call tail } last]
                || !IndependentVariables(last.Patterns) || last.Patterns.Any(IsWildcard)
                || !MatchesVariables(tail.Arguments, last.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || !HasOrdinaryClosedTryTarget(tail) || size.Value <= 0 || size.Value > MaximumBitSize
                || first.Patterns.Any(pattern => !IsWildcard(pattern) && pattern is not Erlang.Pattern.Literal { Value: Atom })
                || first.Patterns.All(IsWildcard) || SourceConstantBits820.TryRead(bits, out _))
            {
                return false;
            }

            int retry = Label();
            for (int i = 0; i < first.Patterns.Count; i++)
            {
                if (first.Patterns[i] is Erlang.Pattern.Literal { Value: Atom key })
                {
                    owner.EmitAtomTest(i, key.Name, retry);
                }
            }

            var field = bits.Segments[0];
            var at = location;
            owner.EmitArithmeticLine(bits.SourceLine, ref at);
            owner.BeginBinaryConstruction(
                0,
                0,
                field.Unit,
                0,
                1
            );
            owner.EmitBinarySegmentPrefix(
                field.Type,
                1,
                field.Unit,
                field.Endian
            );
            owner.LiteralOperand(((Expr.Literal)field.Value).Value);
            owner.LiteralOperand(size);
            owner.instructions.WriteByte(Return);
            Mark(retry);
            EmitPreparedTail(tail, location);

            return true;
        }

        // Factor the shared binary guard out of a literal map column.
        // Absence of a field falls through to the identity/conversion row.
        // A bad binary goes to the same error arm regardless of map shape.
        private bool TryEmitGuardedBinaryColumn(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: { } checkedGuard, Patterns: [Erlang.Pattern.Literal { Value: Atom read }, Erlang.Pattern.Variable x,
                    MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Literal { Value: Atom tag } }] }],
                    Body: var checkedBody
                },
                { Guard: { } normalGuard, Patterns: [Erlang.Pattern.Literal again, Erlang.Pattern.Variable y, var unused], Body: var normalBody },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal other, Erlang.Pattern.Variable bad, var ignored],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, Arguments: [
                        Expr.Tuple { Items: [.., Expr.Variable original] } reason]
                    } raise
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom write }, Erlang.Pattern.Literal { Value: Atom marker }, var any], Body: var literal },
                { Guard: null, Patterns: [Erlang.Pattern.Literal encode, Erlang.Pattern.Variable z, var skip], Body: var encodeBody }]
                || !read.Equals(again.Value) || !read.Equals(other.Value) || !write.Equals(encode.Value) || read.Equals(write)
                || !IsWildcard(unused) || !IsWildcard(ignored) || !IsWildcard(any) || !IsWildcard(skip)
                || IsWildcard(x) || IsWildcard(y) || IsWildcard(z) || IsWildcard(bad)
                || !IsUnaryEntryTest(checkedGuard, AutoImportNames.IsBinary, x)
                || !IsUnaryEntryTest(normalGuard, AutoImportNames.IsBinary, y)
                || !owner.ResolvesErlangBif(raise) || original.Name != bad.Name || reason.Items.Count < 2
                || ReadConstantArguments(reason.Items.SkipLast(1)) is not { } prefix
                || !TryFoldSourceConstant(literal, out var seed) || CompareAtoms(read, write) >= 0
                || Plan(encodeBody, z) is not { } store || Plan(checkedBody, x) is not { } convert
                || Plan(normalBody, y) is not { } keep)
            {
                return false;
            }

            var failures = new List<Action>();
            int reading = Label();
            int writing = Label();
            int ordinary = Label();
            int missing = Label();
            int invalid = Label();
            owner.EmitMembershipSelect(0, failure, [(read, reading), (write, writing)]);
            Mark(writing);
            owner.EmitAtomTest(1, marker.Name, ordinary);
            owner.EmitLiteralReturn(seed);
            Mark(ordinary);
            store(failures);
            Mark(reading);
            EmitProjectionTest(IsMap, 2, missing);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                missing,
                (key, XRegisterTag, 0)
            );
            owner.EmitAtomTest(0, tag.Name, missing);
            EmitProjectionTest(IsBinary, 1, invalid);
            convert(failures);
            Mark(missing);
            EmitProjectionTest(IsBinary, 1, invalid);
            keep(failures);
            Mark(invalid);
            EmitScalarError(
                raise,
                prefix,
                1,
                true
            );
            foreach (var emit in failures)
            {
                emit();
            }

            return true;

            Action<List<Action>>? Plan(Expr expression, Erlang.Pattern.Variable source)
            {
                if (expression is Expr.Variable variable && variable.Name == source.Name)
                {
                    return _ =>
                    {
                        owner.MoveToX0(XRegisterTag, 1);
                        owner.instructions.WriteByte(Return);
                    };
                }

                if (expression is Expr.Call { Function: AutoImportNames.BinaryToList or AutoImportNames.IolistToBinary } call
                    && MatchesVariables(call.Arguments, source) && owner.ResolvesErlangBif(call))
                {
                    return _ =>
                    {
                        owner.MoveToX0(XRegisterTag, 1);
                        EmitPreparedTail(call with
                        {
                            Module = ErlangModuleNames.Module
                        }, location);
                    };
                }

                if (expression is Expr.Match
                    {
                        Pattern: BitPattern
                        {
                            Segments: [
                                { Value: var discard, Specification: var binary }]
                        }, Value: Expr.Call invoke
                    } match
                    && IsWildcard(discard) && HasBinaryRemainder(binary) && MatchesVariables(invoke.Arguments, source)
                    && IsDirectExternal(invoke))
                {
                    return errors =>
                    {
                        int reject = Label();
                        EmitFrameAllocation(2, 0);
                        owner.MoveToX0(XRegisterTag, 1);
                        EmitBranchCall(invoke, location);
                        EmitBitMatchStart(1, reject);
                        EmitBitMatchHeader(
                            1,
                            reject,
                            3,
                            0,
                            binary.Unit
                        );
                        owner.EmitFrameReturn(0);
                        errors.Add(() => EmitBinaryDetailBadMatch(reject, match, invoke));
                    };
                }

                if (expression is Expr.Call
                    {
                        Function: AutoImportNames.Tl, Arguments: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Literal expected], Tail: { } rest },
                            Value: Expr.Call { Arguments: [Expr.List { Tail: null, Items: [var a, Expr.Variable input] }] } target
                        } bound]
                    } drop
                    && IsWildcard(rest) && owner.ResolvesErlangBif(drop) && IsDirectExternal(target)
                    && TryFoldSourceConstant(a, out var head) && input.Name == source.Name)
                {
                    return errors =>
                    {
                        int reject = Label();
                        EmitFrameAllocation(2, 0, 2 * ConsHeapWords);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
                        EmitBranchCons(() => owner.LiteralOperand(head), 0, 0);
                        EmitBranchCall(target, location);
                        EmitProjectList(
                            0,
                            1,
                            2,
                            reject
                        );
                        owner.Op(ExactEqualTest, LabelTag, reject);
                        owner.Operand(XRegisterTag, 1);
                        owner.LiteralOperand(expected.Value);
                        owner.MoveToX0(XRegisterTag, 2);
                        owner.EmitFrameReturn(0);
                        errors.Add(() => EmitBinaryDetailBadMatch(reject, bound, target));
                    };
                }

                return null;
            }
        }
    }
}
