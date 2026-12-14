using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedHeadSearch(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 1 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable ignored }] a,
                    Body: Expr.Call onMatch
                },
                {
                    Guard: null, Patterns: [.., Erlang.Pattern.List { Items: [Erlang.Pattern.Variable unused], Tail: Erlang.Pattern.Variable tail }] b,
                    Body: Expr.Call onMiss
                }]
                || ReadEventRecord(tuple) is not { Alias: null, Fields.Count: 1 } entry
                || !IndependentVariables(a.SkipLast(1).Concat(tuple.Items.Skip(1)), ignored)
                || !IndependentVariables(b.SkipLast(1), unused, tail) || IsWildcard(tail)
                || a.SkipLast(1).Any(IsWildcard) || b.SkipLast(1).Any(IsWildcard)
                || !MatchesVariables(
                    onMatch.Arguments,
                    [.. a.SkipLast(1).Cast<Erlang.Pattern.Variable>(),
                    (Erlang.Pattern.Variable)tuple.Items[entry.Fields.Single().Value]]
                )
                || !MatchesVariables(onMiss.Arguments, [.. b.SkipLast(1).Cast<Erlang.Pattern.Variable>(), tail])
                || !TryResolveOrdinaryCallTarget(onMatch, out _) || !TryResolveOrdinaryCallTarget(onMiss, out _))
                return false;

            int skip = Label();
            int list = function.Arity - 1;
            int head = function.Arity;
            owner.EmitNonemptyList(list, failure);
            owner.EmitListParts(
                list,
                XRegisterTag,
                head,
                XRegisterTag,
                list
            );
            EmitDetailRecordTest(
                head,
                entry.Count,
                entry.Tag,
                skip
            );
            owner.EmitTuplePart(head, entry.Fields.Single().Value, list);
            EmitPreparedTail(onMatch, location);
            Mark(skip);
            EmitPreparedTail(onMiss, location);

            return true;
        }

        private bool TryEmitProjectedLookupAndCons(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, var pattern, Erlang.Pattern.Variable output],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable projected, Expr.Variable key] } lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.List
                            {
                                Items: [Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom reason }, Expr.List { Items: [Expr.Variable item], Tail: null }]
                                }], Tail: Expr.Variable acc
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }],
                            Body: Expr.Call handle
                        }]
                    } decision
                }]
                || missing.Value is TupleTerm || ReadEventRecord(pattern) is not { Alias: { } alias } record
                || !record.Fields.TryGetValue(projected.Name, out int field) || !DistinctBindings(
                    first,
                    second,
                    alias,
                    output,
                    value
                )
                || new[] { first, second, output, value }.Any(name => record.Fields.ContainsKey(name.Name))
                || second.Name != key.Name || second.Name != item.Name || output.Name != acc.Name
                || !MatchesVariables(
                    handle.Arguments,
                    first,
                    second,
                    value,
                    alias,
                    output
                )
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(handle, out _)
                || !HasProvenRecordInput(
                    function,
                    2,
                    record.Tag.Name,
                    record.Count
                ))
                return false;

            int scalar = Label();
            int invalid = Label();
            EmitFrameAllocation(4, 4);
            for (int slot = 0; slot < 4; slot++)
                SaveOutgoingX(3 - slot, slot);

            owner.EmitTuplePart(2, field, 0);
            var at = EmitBranchCall(lookup, location);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(0, 4);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            EmitProtectedProjectionTail(handle, 4, at);
            Mark(scalar);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(missing.Value);
            EmitOwnedRecordHeap(3 + 2 * ConsHeapWords, 0);
            EmitWindowSingleton(YRegisterTag, 2, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(reason.Name)), (XRegisterTag, 0));
            EmitRecordCons(YRegisterTag, 0);
            owner.EmitFrameReturn(4);
            Mark(invalid);
            var line = CaseSourceLocation(decision);
            EmitCaseEnd(line == at ? null : line);

            return true;
        }
    }
}
