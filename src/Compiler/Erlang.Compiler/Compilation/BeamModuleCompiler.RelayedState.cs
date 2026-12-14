using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCorrelatedSelfRequest(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable peer], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Variable destination, Right: Expr.Tuple
                                {
                                    Items: [Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, Expr.Literal tag]
                                }
                            } send,
                    Expr.Receive
                            {
                                Timeout: null, After: null, Clauses: [
                                    {
                                        Guard: null,
                                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable expected, Erlang.Pattern.Variable output] }],
                                        Body: Expr.Variable reply
                                    }]
                            }]
                        }
                    }]
                || !DistinctBindings(peer, output) || !owner.ResolvesErlangBif(self)
                || peer.Name != destination.Name || peer.Name != expected.Name || output.Name != reply.Name)
                return false;

            bool pid = HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
                call.Arguments is [Expr.Variable name] && caller.Clauses.Any(row =>
                {
                    if (!HasUnshadowedInvocation(row, call) || row.Body is not Expr.Sequence sequence)
                        return false;

                    foreach (var item in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(item).Any(node => ReferenceEquals(node, call)))
                            break;

                        if (item is Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call create }
                            && name.Name == value.Name && !IsWildcard(value) && ProducesPid(create))
                            return true;
                    }

                    return false;
                })
            );

            int loop = Label();
            int reject = Label();
            int wait = Label();
            EmitFrameAllocation(1, 1, 3);
            SaveOutgoingX(0, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(tag.Value);
            ReloadOutgoingY(0, 0);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(0, 2, reject);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.Operand(XRegisterTag, 1);
            if (pid)
                owner.EmitTypedRegister(0, PidTypeBits, registerTag: YRegisterTag);
            else
                owner.Operand(YRegisterTag, 0);

            owner.EmitTuplePart(0, 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(1);
            Mark(reject);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            Mark(wait);
            owner.Op(Wait, LabelTag, loop);

            return true;

            bool ProducesPid(Expr.Call producer)
            {
                if (HasOrdinaryClosedTryTarget(producer)
                    && localFunctions.TryGetValue((producer.Function, producer.Arguments.Count), out var target))
                    return target.Clauses.Count > 0 && target.Clauses.All(row => row.Body is Expr.Call call && IsPidBif(call));

                return IsPidBif(producer);
            }

            bool IsPidBif(Expr.Call call) =>
                (call.Function, call.Arguments.Count) is (AutoImportNames.Self, 0) or (AutoImportNames.Spawn or AutoImportNames.SpawnLink, 1 or 2 or 3 or 4)
                    && owner.ResolvesErlangBif(call);
        }

        // The same callback can be reached recursively through the carried
        // state. A proof for the tuple state cannot be reused when that state
        // is unknown, hence the separate fixpoints for each entry fact.
        private bool ReturnsRelayedTuple(Expr expression)
        {
            var active = new HashSet<(string Name, int Arity, bool Known)>();

            return Check(expression, null);

            bool Check(Expr body, string? fact)
            {
                switch (body)
                {
                    case Expr.Tuple or Expr.Literal { Value: TupleTerm }:
                        return true;
                    case Expr.Variable variable:
                        return variable.Name == fact;
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        return Check(sequence.Items[^1], fact);
                    case Expr.Block block:
                        return Check(block.Body, fact);
                    case Expr.Case choice:
                        return choice.Clauses.All(arm => Check(arm.Body, fact));
                    case Expr.Try attempt:
                        return (attempt.Clauses.Count == 0 ? Check(attempt.Body, fact) : attempt.Clauses.All(c => Check(c.Body, fact)))
                            && attempt.Catches.All(c => Check(c.Body, fact));
                    case Expr.Call call when HasOrdinaryClosedTryTarget(call):
                        var target = localFunctions[(call.Function, call.Arguments.Count)];
                        bool known = call.Arguments.Count > 0 && Check(call.Arguments[^1], fact);
                        var key = (target.Name, target.Arity, known);
                        if (!active.Add(key))
                            return true;

                        bool valid = target.Clauses.All(c => Check(c.Body, known && c.Patterns[^1] is Erlang.Pattern.Variable state
                            && !IsWildcard(state) ? state.Name : null));
                        active.Remove(key);

                        return valid;
                    default:
                        return false;
                }
            }
        }

        private bool TryEmitTaggedAccumulatorRelay(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable state] }],
                    Body: Expr.Call { Arguments: [Expr.Variable tail, Expr.Call step] } repeat
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var unused], Tail: { } ignored }, Erlang.Pattern.Variable stopped],
                    Body: Expr.Variable error
                },
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable final], Body: Expr.Variable result }]
                || !DistinctBindings(head, rest, state) || !MatchesVariables(step.Arguments, head, state) || tail.Name != rest.Name
                || !TryResolveOrdinaryCallTarget(step, out _) || !TryResolveOrdinaryCallTarget(repeat, out _)
                || !IndependentVariables([unused, ignored], stopped) || IsWildcard(stopped) || stopped.Name != error.Name
                || !IsEmptyListPattern(empty) || IsWildcard(final) || final.Name != result.Name)
                return false;

            int type = HasOnlyLocalCalls(function, 2, (_, site) => ReturnsRelayedTuple(site.Arguments[1])) ? TupleTypeBits : 0;
            int done = Label();
            int returnState = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitDetailRecordTest(
                1,
                2,
                tag,
                returnState,
                type
            );
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(1, 1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(step, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(repeat, 1, at);
            Mark(done);
            EmitProjectionTest(IsNil, 0, failure);
            Mark(returnState);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
