using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedSuffixCopy(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right], Body: var terminal },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable stop],
                    Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }
                }]
                || IsWildcard(left) || left.Name != right.Name || !TryFoldSourceConstant(terminal, out var result)
                || !DistinctBindings(item, rest, stop) || item.Name != value.Name || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, rest, stop))
                return false;

            int more = Label();
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);
            Mark(more);
            owner.EmitNonemptyList(0, failure);
            EmitFrameAllocation(2, 1);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            EmitBranchCall(recur, location);
            EmitOwnedRecordHeap(2, 1);
            EmitDigitCons(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitQueuedProjection(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple pattern],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Call
                            {
                                Arguments: [Expr.Variable item, Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Function: AutoImportNames.Get,
                                        DynamicRemote: false, Arguments: [var key]
                                    } lookup,
                                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple target], Body: Expr.Variable reference },
                                    {
                                        Guard: null, Patterns: [var fallback], Body: Expr.Call
                                        {
                                            DynamicRemote: false,
                                            Function: AutoImportNames.Error, Arguments: [var reason]
                                        } error
                                    }]
                                }, var opcode]
                            } queue,
                        Expr.Call { Arguments: [var repeated] } receive]
                        }
                    }]
                || ReadEventRecord(pattern) is not { } source || !source.Fields.TryGetValue(item.Name, out int field)
                || ReadEventRecord(target) is not { } env || !env.Fields.TryGetValue(reference.Name, out int selected)
                || source.Fields.Keys.Intersect(env.Fields.Keys, StringComparer.Ordinal).Any() || !IsWildcard(fallback)
                || !TryResolveOrdinaryCallTarget(queue, out _) || !TryResolveOrdinaryCallTarget(receive, out _)
                || !owner.ResolvesErlangBif(error) || !owner.ResolvesErlangBif(lookup)
                || !TryFoldSourceConstant(reason, out var detail) || !TryFoldSourceConstant(key, out var identifier)
                || !TryFoldSourceConstant(opcode, out var id) || !TryFoldSourceConstant(repeated, out var second) || !id.Equals(second))
                return false;

            int rejected = Label();
            EmitDetailRecordTest(
                0,
                source.Count,
                source.Tag,
                failure
            );
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, lookup.Function, 1));
            owner.LiteralOperand(identifier);
            owner.Operand(XRegisterTag, 1);
            EmitDetailRecordTest(
                1,
                env.Count,
                env.Tag,
                rejected
            );
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, selected, 1);
            owner.EmitTuplePart(0, field, 0);
            owner.EmitConstant(id, 2);
            var at = EmitBranchCall(queue, location);
            owner.EmitConstant(second, 0);
            EmitProtectedProjectionTail(receive, 0, at);
            Mark(rejected);
            owner.EmitConstant(detail, 0);
            EmitPreparedTail(error, location);

            return true;
        }
    }
}
