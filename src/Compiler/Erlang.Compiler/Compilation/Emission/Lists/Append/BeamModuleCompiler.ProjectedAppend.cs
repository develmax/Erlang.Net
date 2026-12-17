using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedSecondaryKey(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom primary }, Erlang.Pattern.Variable], Body: var result },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom second }, Erlang.Pattern.Literal { Value: Atom tag }], Body: var special },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }, Erlang.Pattern.Variable], Body: var fallback }]
                || !second.Equals(other) || second.Equals(primary) || !TryFoldSourceConstant(special, out var value)
                || !TryFoldSourceConstant(result, out var shared) || !TryFoldSourceConstant(fallback, out var last) || !shared.Equals(last))
            {
                return false;
            }
            int test = Label();
            int done = Label();
            owner.EmitMembershipSelect(
                0,
                failure,
                new[] { (Key: primary, Target: done), (Key: second, Target: test) }
                .OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms)).Select(pair => ((Term)pair.Key, pair.Target))
            );
            Mark(test);
            owner.EmitAtomTest(1, tag.Name, done);
            owner.EmitLiteralReturn(value);
            Mark(done);
            owner.EmitLiteralReturn(shared);

            return true;
        }

        private sealed record ProjectedAppend(
            Expr.Call Call,
            Expr.Binary Join,
            Term[] Prefix,
            Term Tail
        );

        private ProjectedAppend? ReadProjectedAppend(Expr expression, Erlang.Pattern.Variable modifier, Erlang.Pattern.Variable[] fields)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var prefix,
                        Right: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable source, Right: var last } join
                    },
                    Expr.List { Tail: null } list]
                } call || source.Name != modifier.Name
                || !DistinctBindings([.. fields, modifier]) || !MatchesVariables(list.Items, fields)
                || ReadSmallFormatPrefix(prefix) is not { } literals || !TryFoldSourceConstant(last, out var tail)
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            return new(
                call,
                join,
                literals,
                tail
            );
        }

        private bool TryEmitProjectedAppend(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: var test, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable unused], Body: Expr.Variable same },
                { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable modifier], Body: var body },
                { Guard: null, Patterns: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable token], Body: var other }]
                || !IndependentVariables([unused], input) || IsWildcard(input) || same.Name != input.Name
                || !IsUnaryEntryTest(test, AutoImportNames.IsBinary, input)
                || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister
                || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || ReadProjectedAppend(body, modifier, tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray()) is not { } full
                || ReadProjectedAppend(other, token, [value]) is not { } simple)
            {
                return false;
            }

            int nonBinary = Label();
            int scalar = Label();
            owner.Op(IsBinary, LabelTag, nonBinary);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(nonBinary);
            owner.EmitTupleCheck(0, tuple.Items.Count, scalar);
            Write(full, tuple.Items.Count);
            Mark(scalar);
            Write(simple, 1);

            return true;

            void Write(ProjectedAppend plan, int count)
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(plan.Tail, 1);
                var at = location;
                owner.EmitArithmeticLine(plan.Join.SourceLine, ref at);
                EmitAppend();
                EmitOwnedRecordHeap((count + plan.Prefix.Length) * ConsHeapWords, 1);
                if (count > 1)
                {
                    for (int i = 0; i < count; i++)
                    {
                        owner.EmitTuplePart(
                            0,
                            i,
                            i + 1,
                            YRegisterTag
                        );
                    }
                }
                EmitFormatPrefix(plan.Prefix, 0);
                for (int i = count; i > 0; --i)
                {
                    EmitBranchCons(() => owner.Operand(count == 1 ? YRegisterTag : XRegisterTag, count == 1 ? 0 : i), i == count ? null : i + 1, i);
                }
                EmitRetiredBranch(plan.Call, 1, at);
            }
        }

        private bool TryEmitDeferredPairAppend(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable sink, Erlang.Pattern.Variable item, var shape,
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Call { Arguments: [Expr.Variable selected, Expr.Variable arg] } left,
                                Right: Expr.Call right
                            } join
                        }, Expr.Call { Arguments: [Expr.Variable to, Expr.Variable value, var last] } finish]
                    }
                }]
                || !DistinctBindings(
                    sink,
                    item,
                    first,
                    second,
                    result
                ) || item.Name != arg.Name
                || sink.Name != to.Name || result.Name != value.Name || !TryFoldSourceConstant(last, out var constant)
                || ReadEventRecord(shape) is not { Alias: null } record || !record.Fields.TryGetValue(selected.Name, out int index)
                || new[] { sink, item, first, second, result }.Any(input => record.Fields.ContainsKey(input.Name))
                || !MatchesVariables(right.Arguments, first, second) || !HasProvenRecordInput(
                    function,
                    2,
                    record.Tag.Name,
                    record.Count
                )
                || new[] { left, right, finish }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            EmitFrameAllocation(5, 3);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(2, index, 0);
            var at = EmitBranchCall(left, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(right, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            owner.EmitArithmeticLine(join.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(constant, 2);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(finish, 1, at);

            return true;
        }
    }
}
