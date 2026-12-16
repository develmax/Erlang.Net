using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A catch-all that only returns an incoming argument has no
        // live exception components. Preserve that argument and the try tag.
        private bool TryEmitProtectedInputFallback(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.IsInlineFailure || owner.ModuleOptimizationDisabled
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Try
                    {
                        After: null, Clauses: [],
                        Body: Expr.Call call, Catches: [
                        {
                            Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [var kind, var reason, var trace] }], Body: Expr.Variable result
                        }]
                    }
                } clause]
                || !IsWildcard(kind) || !IsWildcard(reason) || !IsWildcard(trace)
                || !HasUnconditionalParameters(clause) || call.Arguments.Count != function.Arity
                || !MatchesVariables(call.Arguments, clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            int input = Array.FindIndex(clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray(), v => v.Name == result.Name);
            if (input < 0 || result.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            int recover = Label();
            EmitFrameAllocation(function.Arity, 2);
            SaveOutgoingX(input, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, recover);
            EmitBranchCall(call, location);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(recover);
            owner.Op(TryCase, YRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitCheckedReply(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable destination], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable target, Right: Expr.Tuple
                            {
                                Items: [
                        Expr.Literal tag, Expr.Variable request, Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self]
                            }
                        } send,
                    Expr.Receive
                        {
                            Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                        Erlang.Pattern.Literal { Value: Atom response }, Erlang.Pattern.Variable matched]
                                    }], Body: Expr.Literal success
                                }],
                            Timeout: Expr.Literal { Value: Integer delay }, After: Expr.Literal expired
                        }]
                    }
                }]
                || !DistinctBindings(key, destination) || target.Name != destination.Name || request.Name != key.Name
                || matched.Name != key.Name || delay.Value.Sign < 0 || delay.Value > int.MaxValue || !owner.ResolvesErlangBif(self))
            {
                return false;
            }

            int loop = Label();
            int next = Label();
            int wait = Label();
            EmitFrameAllocation(2, 1, 4);
            SaveOutgoingX(0, 0);
            EmitZeroGuardBif(self.Function, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                response,
                next
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(success.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(next);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, loop);
            owner.LiteralOperand(delay);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(expired.Value, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        // The try tag protects only the producer. Exceptions from applying
        // the converted value must propagate outside this catch.
        private bool TryEmitProtectedConversion(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.IsInlineFailure || owner.ModuleOptimizationDisabled
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable options],
                        Body: Expr.Try
                        {
                            Body: Expr.Call convert, After: null, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Call tail }],
                            Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom kind },
                            Erlang.Pattern.Variable reason, var stack]
                                }], Body: Expr.Variable returned
                            }]
                        }
                    }]
                || !DistinctBindings(data, options, result) || !DistinctBindings(data, options, reason)
                || !IsWildcard(stack) || reason.Name != returned.Name || !MatchesVariables(convert.Arguments, data)
                || !MatchesVariables(tail.Arguments, result, options) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(tail, out _) || kind.Name != ErlangExceptionClasses.Throw)
            {
                return false;
            }

            int recover = Label();
            int rethrow = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, recover);
            var at = EmitBranchCall(convert, location);
            owner.Op(TryEnd, YRegisterTag, 1);
            ReloadOutgoingY(0, 1);
            if (tail.Module is null && entries.TryGetValue((tail.Function, 2), out int entry))
            {
                EmitTailLocal(owner.LocalCallTarget(tail.Function, 2, entry), 2, 2);
            }
            else
            {
                EmitBranchTail(tail, 2, at);
            }
            Mark(recover);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, rethrow);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }
    }
}
