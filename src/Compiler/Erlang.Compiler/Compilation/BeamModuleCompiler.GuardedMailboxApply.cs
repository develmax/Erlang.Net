using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ProvesGuardedArgument(FunctionDefinition root, int index, string test)
        {
            var pending = new Queue<(FunctionDefinition Function, int Input)>();
            var visited = new HashSet<(string Name, int Arity, int Input)>();
            pending.Enqueue((root, index));
            bool guarded = false;
            while (pending.TryDequeue(out var current))
            {
                var (target, column) = current;
                if (!visited.Add((target.Name, target.Arity, column)))
                {
                    continue;
                }

                if (!CanEmitClosedTryTuple(target) || !HasOnlyLocalCalls(target, target.Arity, Accepts))
                {
                    return false;
                }

                bool Accepts(FunctionDefinition caller, Expr.Call call)
                {
                    if (call.Arguments[column] is not Expr.Variable input)
                    {
                        return false;
                    }

                    var row = caller.Clauses.FirstOrDefault(arm => HasUnshadowedInvocation(arm, call));
                    if (row is null)
                    {
                        return false;
                    }

                    if (Checked(row) || LocalFunctionEntries.Walk(row.Body).OfType<Expr.Case>()
                        .Any(choice => choice.Clauses.Any(Checked)))
                    {
                        guarded = true;

                        return true;
                    }

                    int source = Array.FindIndex(
                        row.Patterns.ToArray(),
                        item => item is Erlang.Pattern.Variable parameter && parameter.Name == input.Name && !IsWildcard(parameter)
                    );
                    if (source < 0)
                    {
                        return false;
                    }

                    pending.Enqueue((caller, source));

                    return true;

                    bool Checked(Clause arm) =>
                        arm.Guard is { } guard && IsDirectStateBif(guard, test, input.Name)
                        && LocalFunctionEntries.Walk(arm.Body).Any(child => ReferenceEquals(child, call));
                }
            }

            return guarded;
        }

        private sealed record PeerSignal(Atom Tag, Atom Reason, Expr.Call Tail);

        private PeerSignal? ReadPeerExit(Clause clause, Erlang.Pattern.Variable[] scope)
        {
            if (clause is not
                {
                    Guard: { } guard,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable peer, Erlang.Pattern.Variable cause] }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                    Expr.Literal { Value: Atom reason }, Expr.Variable a, Expr.Variable b]
                        }]
                    } action
                }
                || !DistinctBindings([.. scope, peer, cause]) || !IsDirectStateBif(guard, AutoImportNames.IsPid, peer.Name)
                || peer.Name != a.Name || cause.Name != b.Name
                || !TryResolveOrdinaryCallTarget(action, out var target, allowControlTransfer: true))
            {
                return null;
            }

            return new(tag, reason, action with { Module = target });
        }

        private void EmitPeerExit(PeerSignal signal, int skip, int frame)
        {
            owner.Op(IsPid, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(4, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(signal.Reason);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                signal.Tail,
                signal.Tail.Module,
                [],
                []
            ), location, frame);
        }

        private void EmitPortComparison(int register, int slot, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
            owner.EmitTypedRegister(slot, PortTypeBits, registerTag: YRegisterTag);
        }

        private void EmitPortEnvelope(
            int skip,
            int pair,
            int triple,
            Atom tag
        )
        {
            owner.EmitTupleArityDispatch(skip, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomTest(1, tag.Name, skip);
        }

        private void EmitPortEnvelopePayload(int skip, int pair, Atom tag)
        {
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                tag,
                2
            );
        }

        private void EmitPortWait(
            int loop,
            int skip,
            int wait,
            int timeoutSlot
        )
        {
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, loop);
            owner.Operand(YRegisterTag, timeoutSlot);
            owner.instructions.WriteByte(ReceiveTimeout);
        }

        private bool TryEmitReceivingApply(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable port, Erlang.Pattern.Variable module, Erlang.Pattern.Variable name,
                        Erlang.Pattern.Variable args, Erlang.Pattern.Variable delay],
                    Body: Expr.Receive
                    {
                        Timeout: Expr.Variable timeout, After: { } after, Clauses: [
                        {
                            Guard: { } first, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Variable channel, Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Variable payload]
                                }]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    DynamicRemote: true, Arguments: [
                                Expr.Variable m, Expr.Variable f, Expr.List
                                    {
                                        Tail: null, Items: [Expr.List
                                        {
                                            Items: [Expr.Variable data], Tail: Expr.Variable list
                                        }]
                                    }]
                                } apply,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c]
                                    }], Body: Expr.Call next
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                        Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Tuple tuple]
                                    }], Body: Expr.Tuple result
                                }]
                            }
                        },
                        {
                            Guard: { } second, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom signal }, Erlang.Pattern.Variable source, Erlang.Pattern.Variable reason]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom returned }, Expr.Variable same, Expr.Variable cause] }
                        },
                        var peer]
                    }
                }]
                || delay.Name != timeout.Name || !TryFoldSourceConstant(after, out var expired)
                || port.Name != channel.Name || port.Name != source.Name || port.Name != same.Name
                || returned.Name != signal.Name || reason.Name != cause.Name || m.Name != module.Name || f.Name != name.Name
                || args.Name != list.Name || data.Name != payload.Name
                || !IsDirectStateBif(first, AutoImportNames.IsPort, port.Name)
                || !IsDirectStateBif(second, AutoImportNames.IsPort, port.Name)
                || !MatchesVariables(
                    next.Arguments,
                    port,
                    a,
                    b,
                    c,
                    delay
                ) || !HasOrdinaryClosedTryTarget(next)
                || tuple.Items.Count == 0 || tuple.Items.Any(item => item is not Erlang.Pattern.Variable))
            {
                return false;
            }

            Erlang.Pattern.Variable[] scope = [port, module, name, args, delay];
            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. scope, payload, a, b, c]) || !DistinctBindings([.. scope, reason])
                || !DistinctBindings([.. scope, payload, .. fields]) || !MatchesVariables(result.Items, fields)
                || ReadPeerExit(peer, scope) is not { } fallback || fallback.Tag.Name != signal.Name
                || !ProvesGuardedArgument(function, 0, AutoImportNames.IsPort))
            {
                return false;
            }

            int loop = Label();
            int triple = Label();
            int linked = Label();
            int pair = Label();
            int resume = Label();
            int finish = Label();
            int skip = Label();
            int wait = Label();
            int invalid = Label();
            EmitBranchFrame(5, 0);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitPortEnvelope(
                skip,
                pair,
                triple,
                signal
            );
            EmitPortComparison(2, 4, linked);
            EmitOwnedRecordHeap(4, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(signal);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(5);
            Mark(linked);
            EmitPeerExit(fallback, skip, 5);
            EmitPortEnvelopePayload(skip, pair, tag);
            EmitPortComparison(1, 4, skip);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.instructions.WriteByte(PutList);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            EmitFrameInitialization(1, 4);
            owner.EmitCallLine(apply, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            owner.EmitTupleArityDispatch(invalid, [(2, finish), (3, resume)]);
            Mark(resume);
            for (int i = 0; i < 3; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
            }

            ReloadOutgoingY(0, 4);
            ReloadOutgoingY(4, 0);
            EmitPreparedFrameTail(new EntryCall(
                next,
                null,
                [],
                []
            ), location, 5);
            Mark(finish);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, ok.Name, invalid);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTupleCheck(1, fields.Length, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(5);
            EmitPortWait(
                loop,
                skip,
                wait,
                0
            );
            owner.EmitConstant(expired, 0);
            owner.EmitFrameReturn(5);
            EmitBooleanCaseFailure(invalid, null);

            return true;
        }
    }
}
