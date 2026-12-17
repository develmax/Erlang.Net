using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitBoundMessageResult(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !owner.ReceiveOptimizationEnabled || recursiveClosure is not null || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key],
                        Body: Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom accept },
                            Erlang.Pattern.Variable value]
                                } shortShape], Body: Expr.Variable result
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom reject },
                            Erlang.Pattern.Variable expected, ..]
                                } longShape],
                                Body: Expr.Call { Arguments: [Expr.Tuple payload] } call
                            }]
                        }
                    }]
                || !DistinctBindings(key, value) || value.Name != result.Name || expected.Name != key.Name
                || longShape.Items.Count <= shortShape.Items.Count || longShape.Items.Count >= FirstReservedXRegister
                || !IndependentVariables(longShape.Items.Skip(2), key)
                || !TryResolveOrdinaryCallTarget(call, out _, allowControlTransfer: true))
                return false;

            var fields = longShape.Items.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(fields) || !MatchesVariables(payload.Items, fields.Reverse().ToArray()))
                return false;

            int loop = Label();
            int longer = Label();
            int shorter = Label();
            int skip = Label();
            int wait = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitProjectionTest(IsTuple, 0, skip);
            EmitTwoArities(
                shortShape.Items.Count,
                shorter,
                longShape.Items.Count,
                longer,
                skip
            );
            Mark(longer);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, reject.Name, skip);
            EmitReceiveCompare(
                2,
                0,
                skip,
                false
            );
            EmitOwnedRecordHeap(fields.Length + 1, 1);
            for (int i = 0; i < fields.Length; i++)
                owner.EmitTuplePart(0, i + 2, i + 1 == fields.Length ? 0 : i + 1);

            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, fields.Length);
            owner.Operand(XRegisterTag, 0);
            for (int i = fields.Length - 1; i > 0; i--)
                owner.Operand(XRegisterTag, i);

            EmitBranchTail(call, 1, location);
            Mark(shorter);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, accept.Name, skip);
            owner.EmitTuplePart(0, 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(1);
            EmitWaitEdges(loop, skip, wait);

            return true;
        }

        private bool TryEmitProtectedListProbe(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Try
                    {
                        Body: Expr.Call probe, After: null, Clauses: [..,
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom } again], Body: Expr.Call { Module: null, DynamicRemote: false } recur },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Variable returned }],
                        Catches: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } reason], Body: var recovered }]
                    } attempt
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.List { Items.Count: 0, Tail: null }
                        or Erlang.Pattern.Literal { Value: Nil }], Body: var exhausted
                }]
                || !DistinctBindings(
                    context,
                    item,
                    tail,
                    result
                ) || result.Name != returned.Name
                || !reason.Items.All(IsWildcard) || !TryFoldSourceConstant(recovered, out var caught)
                || !TryFoldSourceConstant(exhausted, out var empty) || !MatchesVariables(probe.Arguments, context, item)
                || !TryResolveOrdinaryCallTarget(probe, out _) || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, context, tail))
                return false;

            foreach (var row in attempt.Clauses.SkipLast(2))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom } pattern], Body: Expr.Literal value }
                    || !pattern.Value.Equals(value.Value) || pattern.Value.Equals(again.Value))
                    return false;
            }

            int noItem = Label();
            int handler = Label();
            int success = Label();
            owner.EmitNonemptyList(1, noItem);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(0, 1);
            owner.EmitListParts(
                1,
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(probe, location);
            owner.Op(TryEnd, YRegisterTag, 2);
            owner.Op(ExactEqualTest, LabelTag, success);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(again.Value);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(recur, 3, at);
            Mark(success);
            owner.EmitFrameReturn(3);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 2);
            owner.EmitConstant(caught, 0);
            owner.EmitFrameReturn(3);
            Mark(noItem);
            EmitProjectionTest(IsNil, 1, failure);
            owner.EmitConstant(empty, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
