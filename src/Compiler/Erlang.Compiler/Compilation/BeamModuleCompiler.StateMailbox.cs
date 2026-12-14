using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StateReceiver(
            FunctionDefinition Function,
            Erlang.Pattern.Variable Parent,
            EventRecord State,
            string Resource,
            int Position
        )
        {
            internal Dictionary<RecordUpdateField, int> Refinements { get; } = new(ReferenceEqualityComparer.Instance);

            internal bool Fresh(params Erlang.Pattern.Variable[] names) =>
                DistinctBindings(names) && names.All(name => name.Name != Parent.Name
                    && name.Name != State.Alias!.Name && name.Name != Resource);

            internal bool Repeats(Expr expression) =>
                expression is Expr.Call { Module: null, DynamicRemote: false } call && call.Function == Function.Name
                && MatchesVariables(call.Arguments, Parent, State.Alias!);

            internal RecordUpdateField? Transition(Expr expression) =>
                expression is Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable parent, Expr.RecordUpdate { Value: Expr.Variable source, Fields: [var change] } update]
                } call && call.Function == Function.Name && parent.Name == Parent.Name && source.Name == State.Alias!.Name
                    && update.Name == State.Tag.Name && update.Arity == State.Count ? change : null;
        }

        private sealed record MessageAction(int Temporaries, bool Protected, Action Emit);

        // Partition tuple widths first, then share the discriminator column.
        // A trailing catch-all consumes every remaining message. Testing all
        // commands before emitting keeps a mixed or overlapping table on the
        // ordinary selective receive path.
        private bool TryEmitStateMailbox(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !CanEmitClosedTryTuple(function)
                || function.Clauses is not
                [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable parent, var pattern],
                        Body: Expr.Sequence
                        {
                            Items: [var first, Expr.Receive
                            {
                                Timeout: Expr.Literal { Value: Integer timeout }, After: { } after,
                                Clauses: [.., { Guard: null, Patterns: [var any], Body: var fallback }] and var arms
                            }]
                        }
                    }
                ]
                || !IsEffectWildcard(any) || timeout.Value.Sign < 0 || timeout.Value > uint.MaxValue
                || ReadEventRecord(pattern) is not { Alias: { } state, Fields.Count: 1 } record
                || !DistinctBindings(parent, state) || record.Fields.ContainsKey(parent.Name)
                || UnwrapWildcardMatch(first) is not Expr.Call tick || !MatchesVariables(tick.Arguments, state)
                || !HasOrdinaryClosedTryTarget(tick))
            {
                return false;
            }

            var resource = record.Fields.Single();
            var loop = new StateReceiver(
                function,
                parent,
                record,
                resource.Key,
                resource.Value
            );
            if (!loop.Repeats(fallback) || !loop.Repeats(after))
            {
                return false;
            }

            var pairs = new SortedDictionary<Atom, MessageAction>(AtomDispatchOrder);
            var triples = new SortedDictionary<Atom, MessageAction>(AtomDispatchOrder);
            int index = 0;
            for (; index < arms.Count - 1; index++)
            {
                if (arms[index] is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable from, Erlang.Pattern.Literal { Value: Atom key }, ..] and var items }]
                    } clause)
                {
                    break;
                }

                if (items.Count == 2 && loop.Fresh(from) && ReadStateQuery(loop, from, clause.Body) is { } query)
                {
                    if (!pairs.TryAdd(key, query))
                    {
                        return false;
                    }
                }
                else if (items is [_, _, Erlang.Pattern.Variable payload] && loop.Fresh(from, payload)
                    && ReadStateRequest(
                        loop,
                        from,
                        payload,
                        clause.Body
                    ) is { } request)
                {
                    if (!triples.TryAdd(key, request))
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            var rest = arms.Skip(index).SkipLast(1).ToArray();
            Action<int>? unmatched = rest.Length == 0 ? null : ReadLinkedSignals(loop, rest);
            if (rest.Length != 0 && unmatched is null || pairs.Count < 2 || triples.Count < 2
                || !HasProvenRecordInput(
                    function,
                    1,
                    record.Tag.Name,
                    record.Count
                ))
            {
                return false;
            }

            var actions = triples.Values.Concat(pairs.Values).ToArray();
            int scratch = actions.Max(action => action.Temporaries);
            // The incoming record and parent span the whole receive. Keep
            // the resource projection below them and the catch tag above.
            if (scratch != MailboxFrame.Scratch || !actions.Any(action => action.Protected))
            {
                return false;
            }

            int scan = Label();
            int wait = Label();
            int consume = Label();
            int two = Label();
            int three = Label();
            EmitFrameAllocation(function.Arity, MailboxFrame.Size);
            owner.EmitSlotKills([0, 1, MailboxFrame.Resource, MailboxFrame.Catch]);
            SaveOutgoingX(1, MailboxFrame.State);
            SaveOutgoingX(0, MailboxFrame.Parent);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(tick, location);
            owner.Op(GetTupleElement, YRegisterTag, MailboxFrame.State);
            owner.Operand(BeamWire.UnsignedTag, resource.Value);
            owner.Operand(YRegisterTag, MailboxFrame.Resource);
            EmitMailboxArityScan(
                scan,
                wait,
                consume,
                two,
                three
            );
            Mark(three);
            EmitMailboxFields(3);
            int other = unmatched is null ? consume : Label();
            Dispatch(triples, 2, other);
            if (unmatched is not null)
            {
                Mark(other);
                unmatched(consume);
            }

            Mark(two);
            EmitMailboxFields(2);
            Dispatch(pairs, 0, consume);
            Mark(consume);
            owner.instructions.WriteByte(RemoveMessage);
            EmitStateRecurrence(loop, MailboxFrame.Size);
            EmitLiteralWaitTimeout(scan, wait, timeout);
            EmitStateRecurrence(loop, MailboxFrame.Size);

            return true;

            void Dispatch(SortedDictionary<Atom, MessageAction> entriesByKey, int register, int failure)
            {
                var blocks = entriesByKey.Reverse().Select(entry => (entry.Key, entry.Value, Target: Label())).ToArray();
                owner.EmitMembershipSelect(register, failure, blocks.Reverse().Select(block => ((Term)block.Key, block.Target)));
                foreach (var block in blocks)
                {
                    Mark(block.Target);
                    block.Value.Emit();
                }
            }
        }

        private static class MailboxFrame
        {
            internal const int Scratch = 2;
            internal const int Resource = Scratch;
            internal const int State = Resource + 1;
            internal const int Parent = State + 1;
            internal const int Catch = Parent + 1;
            internal const int Size = Catch + 1;
        }

        private void EmitStateRecurrence(
            StateReceiver loop,
            int slots,
            RecordUpdateField? update = null,
            int type = 0,
            int? unit = null
        )
        {
            int state = slots == MailboxFrame.Size ? MailboxFrame.State : slots == 3 ? 0 : 1;
            int parent = slots == MailboxFrame.Size ? MailboxFrame.Parent : 1 - state;
            if (update is not null)
            {
                EmitOwnedRecordHeap(loop.State.Count + 1, 0);
                Term? constant = type == 0 && TryFoldSourceConstant(update.Value, out var value) ? value : null;
                EmitOwnedRecordUpdate(
                    loop.State.Count,
                    YRegisterTag,
                    state,
                    1,
                    [(update.Index, YRegisterTag, 2, constant)],
                    operandType: type,
                    operandUnit: unit
                );
            }
            else
            {
                ReloadOutgoingY(state, 1);
            }

            ReloadOutgoingY(parent, 0);
            EmitTailLocal(owner.LocalCallTarget(loop.Function.Name, 2, entries[(loop.Function.Name, 2)]), 2, slots);
        }

        private void CompactMailboxState(int discarded = 0)
        {
            owner.MoveRegister(
                YRegisterTag,
                MailboxFrame.State - discarded,
                YRegisterTag,
                MailboxFrame.Catch - discarded
            );
            EmitRangeTrim(MailboxFrame.Parent - discarded, 2);
        }

        private void EmitMailboxSend(Expr.Binary send, BeamSourceLocation previous)
        {
            owner.EmitArithmeticLine(send.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
        }
    }
}
