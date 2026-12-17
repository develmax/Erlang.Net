using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ProvesGuardedArgument(
            FunctionDefinition root,
            int index,
            string test,
            bool allowConjunction = false
        )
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
                        arm.Guard is { } guard
                        && (allowConjunction
                            ? PredicateConjuncts(guard).Any(predicate => IsDirectStateBif(predicate, test, input.Name))
                            : IsDirectStateBif(guard, test, input.Name))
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

        private bool TryEmitBoundMailbox(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: var expression }]
                || IsWildcard(input))
            {
                return false;
            }

            if (expression is Expr.Sequence { Items: [Expr.Try attempt, Expr.Receive scan] })
            {
                return TryEmitCaughtMailbox(input, attempt, scan);
            }

            if (expression is not Expr.Receive
                {
                    After: null, Timeout: null, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                                Pattern.Variable sender, Pattern.Tuple
                            {
                                Items: [
                                    Pattern.Literal { Value: Atom packet },
                                    Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail }]
                            }]
                        }],
                        Body: Expr.Call { Arguments: [Expr.Variable code, Expr.Variable data] } action
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                                Pattern.Literal { Value: Atom tag }, Pattern.Variable peer, Pattern.Variable unused]
                        }],
                        Body: var dropped
                    }]
                }
                || !DistinctBindings(input, head, tail) || input.Name != sender.Name || input.Name != peer.Name
                || input.Name == unused.Name || code.Name != head.Name || data.Name != tail.Name
                || !HasOrdinaryClosedTryTarget(action) || !AttributeLiteral.TryNormalizeConstant(dropped, out var result))
            {
                return false;
            }

            bool port = ProvesGuardedArgument(
                function,
                0,
                AutoImportNames.IsPort,
                allowConjunction: true
            );
            int loop = Label();
            int triple = Label();
            int pair = Label();
            int skip = Label();
            int wait = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(1, tag.Name, skip);
            Compare(0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(1);

            // Shape failures and mismatched senders all advance the same
            // cursor. No successful branch needs the entire message.
            EmitPortEnvelopePayload(skip, pair, packet);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitNonemptyList(0, skip);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            Compare(1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(RemoveMessage);
            EmitTerminalCallTail(
                action,
                null,
                true,
                1
            );
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            Mark(wait);
            owner.Op(Wait, LabelTag, loop);

            return true;

            void Compare(int register)
            {
                if (port)
                {
                    EmitPortComparison(register, 0, skip);
                }
                else
                {
                    EmitReceiveCompare(
                        register,
                        0,
                        skip,
                        false
                    );
                }
            }
        }

        private bool TryEmitCaughtMailbox(Pattern.Variable input, Expr.Try attempt, Expr.Receive scan)
        {
            if (attempt is not
                {
                    Body: Expr.Call { DynamicRemote: false, Module: not null, Arguments: [Expr.Variable actual] } effect,
                    Clauses.Count: 0, After: null,
                    Catches: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                        Pattern.Literal { Value: Atom kind }, var reason, var stack]
                            }], Body: var discard
                        }]
                } || actual.Name != input.Name || !IsWildcard(reason) || !IsWildcard(stack)
                || !AttributeLiteral.TryNormalizeConstant(discard, out _)
                || scan is not
                {
                    Timeout: Expr.Literal { Value: Integer { Value.IsZero: true } }, After: { } after,
                    Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                        Pattern.Literal { Value: Atom tag }, Pattern.Variable bound, Pattern.Variable unused]
                            }], Body: var accepted
                        }]
                } || bound.Name != input.Name || unused.Name == input.Name
                || !AttributeLiteral.TryNormalizeConstant(after, out var expired)
                || !AttributeLiteral.TryNormalizeConstant(accepted, out var matched))
            {
                return false;
            }

            // The protected result is discarded on both normal exits.
            // Keep the original exception registers intact until the class
            // check succeeds. The handler falls through to the receive loop.
            int handler = Label();
            int loop = Label();
            int skip = Label();
            int timeout = Label();
            int rethrow = Label();
            EmitFrameAllocation(1, 2);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            EmitBranchCall(effect, location);
            owner.Op(TryEnd, YRegisterTag, 1);
            JumpTo(loop);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, rethrow);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, timeout);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                3,
                tag,
                skip
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitReceiveCompare(
                0,
                0,
                skip,
                false
            );
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(matched, 0);
            owner.EmitFrameReturn(2);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            Mark(timeout);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(expired, 0);
            owner.EmitFrameReturn(2);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private bool TryEmitReceivingApply(FunctionDefinition function)
        {
            if (TryEmitBoundMailbox(function))
            {
                return true;
            }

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
