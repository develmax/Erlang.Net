using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Exactly one subexpression may call out. Materialize the surrounding
        // pure tuples and list cells only when its value is available. A fresh
        // unnamed temporary stands for the result in X0, never a source binding.
        private sealed record DeferredListAction(Expr.Call Invoke, Expr.Call Producer, CallArgumentConstructions Arguments);

        private DeferredListAction? ReadDeferredListAction(
            Expr.Call invoke,
            Dictionary<string, int> saved,
            string? projected = null
        )
        {
            if (invoke.Arguments.Count >= FirstReservedXRegister || !BindActionCall(ref invoke))
            {
                return null;
            }

            var inputs = new Dictionary<string, int> { [string.Empty] = 0 };
            if (projected is not null)
            {
                inputs.Add(projected, 1);
            }

            var producers = new List<Expr.Call>();
            var arguments = new List<Expr>();
            foreach (Expr argument in invoke.Arguments)
            {
                // Appending a syntactically proper list is equivalent to
                // constructing its spine over the supplied tail.
                Expr normalized = argument is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.List { Tail: null } list, Right: Expr.Variable suffix
                }
                    ? list with
                    {
                        Tail = suffix
                    } : argument;
                arguments.Add(BeamTargetedInlining.Rewrite(
                    normalized,
                    item => item,
                    rewriteScope: item =>
                {
                    if (item is not Expr.Call producer)
                    {
                        return item is Expr.Tuple or Expr.List ? null : item;
                    }

                    producers.Add(producer);

                    return new Expr.Variable(string.Empty);
                }
                ));
            }

            if (producers is not [var call] || !BindActionCall(ref call)
                || ReadCallArgumentConstructions(
                    arguments,
                    -1,
                    saved,
                    inputs: inputs
                ) is not { } plan
                || plan.Live != inputs.Count || plan.Loads.Count != 0 || plan.Moves.Count != 0)
            {
                return null;
            }

            return new(invoke, call, plan);
        }

        // The literal branch does not bind any fields. A producer chain
        // passing its result to unary calls needs only a continuation slot.
        private Action? ReadClosedMapEffects(Expr body)
        {
            if (body is not Expr.Sequence { Items: [Expr.Call action, Expr.Call last] }
                || last.Arguments.Count >= FirstReservedXRegister
                || ReadEntryCall(last, [], allowControlTransfer: true) is not { } tail
                || ReadDeferredListAction(action, []) is not { } effect)
            {
                return null;
            }

            var calls = new List<Expr.Call>();
            var current = effect.Producer;
            while (current.Arguments is [Expr.Call nested])
            {
                calls.Add(current);
                current = nested;
                if (!BindActionCall(ref current))
                {
                    return null;
                }
            }

            if (ReadImmediateAction(current) is not { } initial)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(0, 0);
                var at = EmitImmediateAction(initial, location);
                for (int i = calls.Count - 1; i >= 0; i--)
                {
                    at = EmitBranchCall(calls[i], at);
                }

                EmitCallArgumentConstructions(effect.Arguments, -1);
                at = EmitBranchCall(effect.Invoke, at);
                EmitEntryCallArguments(tail);
                EmitPreparedFrameTail(tail, at, 0);
            };
        }

        private sealed record CheckedMailboxReply(
            Erlang.Pattern.Variable Recipient,
            Term Selector,
            Expr.Match Check,
            Expr.Call Effect,
            Term Expected,
            Expr.Binary SendExpression,
            Term Reply
        );

        private CheckedMailboxReply? ReadCheckedMailboxReply(Expr.Receive receive, Erlang.Pattern.Variable token)
        {
            if (receive is not
                {
                    Timeout: null, After: null,
                    Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable recipient, Erlang.Pattern.Literal selector]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call effect } check,
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: var reply
                                } send
                                ]
                            }
                        }
                    ]
                }
                || !DistinctBindings(token, recipient) || to.Name != recipient.Name
                || !MatchesVariables(effect.Arguments, token) || !BindActionCall(ref effect)
                || !TryFoldSourceConstant(reply, out var response))
            {
                return null;
            }

            return new(
                recipient,
                selector.Value,
                check,
                effect,
                expected.Value,
                send,
                response
            );
        }

        private void EmitCheckedMailboxReply(CheckedMailboxReply plan, int token, BeamSourceLocation previous)
        {
            int scan = Label();
            int retry = Label();
            int wait = Label();
            int failed = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleCheck(0, 2, retry);
            owner.EmitTuplePart(0, 1, 1);
            EmitColumnComparison(1, plan.Selector, retry);

            // No other message field is needed until after the effect.
            // Keep the original pair in the last dead slot until committed.
            int message = token - 1;
            SaveOutgoingX(0, message);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(token, 0);
            owner.MoveRegister(
                YRegisterTag,
                message,
                YRegisterTag,
                token
            );
            EmitRangeTrim(token, 1);
            var at = EmitBranchCall(plan.Effect, previous);
            EmitColumnComparison(0, plan.Expected, failed);
            owner.EmitTuplePart(
                0,
                0,
                0,
                YRegisterTag
            );
            owner.EmitConstant(plan.Reply, 1);
            EmitMailboxSend(plan.SendExpression, at);
            owner.EmitFrameReturn(1);
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            EmitColumnMatchFailure(
                failed,
                plan.Check,
                XRegisterTag,
                0
            );
        }

        private bool TryEmitDeferredMapReceiver(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                { Guard: null, Patterns: [MapPattern selector], Body: var early },
                {
                    Guard: null, Patterns: [MapPattern fields],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable processed,
                            Value: Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Variable first] } read, ..] } transform
                        },
                            ..,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable suffix,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable tested, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Tuple shape], Body: var yes },
                                { Guard: null, Patterns: [var any], Body: var no }
                                    ]
                            }
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable token]
                            },
                            Value: Expr.Call open
                        } acquired,
                            Expr.Match
                        {
                            Pattern: var singleton,
                            Value: Expr.Call { Arguments: [Expr.Variable lookup, ..] } query
                        } found,
                            Expr.Call report,
                            Expr.Receive receive
                        ]
                    } sequence
                }]
                || ReadLiteralMapColumns(selector) is not [{ Key: var key, Expected: { } expected }]
                || ReadClosedMapEffects(early) is not { } terminal
                || ReadAtomMapFields(fields) is not { Length: 3 } inputs
                || ReadTaggedSingleton(singleton) is not { } pair
                || !IsEffectWildcard(any) || !shape.Items.All(IsEffectWildcard)
                || !TryFoldSourceConstant(yes, out var matched) || !TryFoldSourceConstant(no, out var other)
                || !BindActionCall(ref read) || first.Name == tested.Name
                || transform.Arguments.Count >= FirstReservedXRegister || query.Arguments.Count >= FirstReservedXRegister
                || ReadEntryCall(transform, [], preparedOperand: 0) is not { } convert
                || lookup.Name != token.Name || ReadEntryCall(query, [], preparedOperand: 0) is not { } inspect
                || ReadCheckedMailboxReply(receive, token) is not { } reply
                || !DistinctBindings([.. inputs.Select(item => item.Variable), processed, suffix, token, pair.Value, reply.Recipient]))
            {
                return false;
            }

            var registers = inputs.Select((item, index) => (item.Variable.Name, Register: index + 1))
                .ToDictionary(item => item.Name, item => item.Register);
            if (!registers.TryGetValue(first.Name, out int argument)
                || !registers.TryGetValue(tested.Name, out int retained))
            {
                return false;
            }

            // Two input fields outlive the first call. Keep the second
            // match's head whole through the report's producer. Its payload
            // is projected only on the checked singleton edge.
            const int suffixSlot = 0;
            const int processedSlot = 1;
            const int testedSlot = 2;
            const int temporary = 3;
            const int frame = temporary + 1;
            var extra = registers.Single(item => item.Value != argument && item.Value != retained);
            var saved = new Dictionary<string, int>
            {
                [tested.Name] = testedSlot,
                [extra.Key] = temporary,
                [processed.Name] = processedSlot,
                [suffix.Name] = suffixSlot
            };
            if (ReadDeferredListAction(open, saved) is not { Producer.Arguments.Count: 0 } acquire
                || ReadDeferredListAction(report, new() { [processed.Name] = processedSlot }, pair.Value.Name) is not { } notify
                || !MatchesVariables(notify.Producer.Arguments, new Erlang.Pattern.Variable(tested.Name)))
            {
                return false;
            }

            var effects = new List<ImmediateAction>();
            foreach (var statement in sequence.Items.Skip(1).SkipLast(5))
            {
                if (UnwrapWildcardMatch(statement) is not Expr.Call call || ReadImmediateAction(call) is not { } action)
                {
                    return false;
                }

                effects.Add(action);
            }

            // Across both clauses X0 is still the original argument on
            // every edge to func_info. A failed key test can retry the
            // second row without repeating is_map.
            int next = Label();
            EmitMapTest(0, failure);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                next,
                (key, XRegisterTag, 1)
            );
            EmitColumnComparison(1, expected, next);
            terminal();
            Mark(next);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                inputs.Select((item, index) => (item.Key, XRegisterTag, index + 1)).ToArray()
            );
            EmitGeneralFrame(inputs.Length + 1, 2, frame);
            SaveOutgoingX(retained, testedSlot);
            SaveOutgoingX(extra.Value, temporary);
            owner.MoveRegister(
                XRegisterTag,
                argument,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(read, location);
            EmitEntryCallArguments(convert);
            at = EmitBranchCall(transform with
            {
                Module = convert.Module
            }, at);
            SaveOutgoingX(0, processedSlot);
            foreach (var action in effects)
            {
                at = EmitImmediateAction(action, at);
            }

            int miss = Label();
            int join = Label();
            owner.Op(IsTuple, LabelTag, miss);
            owner.Operand(YRegisterTag, testedSlot);
            owner.Op(TestArity, LabelTag, miss);
            owner.Operand(YRegisterTag, testedSlot);
            owner.Operand(BeamWire.UnsignedTag, shape.Items.Count);
            owner.EmitConstant(matched, suffixSlot, YRegisterTag);
            JumpTo(join);
            Mark(miss);
            owner.EmitConstant(other, suffixSlot, YRegisterTag);
            Mark(join);

            int badOpen = Label();
            int badQuery = Label();
            at = EmitBranchCall(acquire.Producer, at);
            EmitCallArgumentConstructions(acquire.Arguments, -1);
            owner.EmitSlotKills([suffixSlot, temporary]);
            at = EmitBranchCall(acquire.Invoke, at);
            EmitDetailRecordTest(
                0,
                2,
                success,
                badOpen
            );
            EmitRangeProjection(0, 1, temporary);
            EmitEntryCallArguments(inspect);
            ReloadOutgoingY(temporary, 0);
            at = EmitBranchCall(query with
            {
                Module = inspect.Module
            }, at);
            owner.EmitNonemptyList(0, badQuery);
            owner.EmitListParts(
                0,
                YRegisterTag,
                suffixSlot,
                XRegisterTag,
                1
            );
            owner.Op(IsTaggedTuple, LabelTag, badQuery);
            owner.Operand(YRegisterTag, suffixSlot);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(pair.Tag);
            EmitProjectionTest(IsNil, 1, badQuery);
            ReloadOutgoingY(testedSlot, 0);
            owner.EmitSlotKills([testedSlot]);
            at = EmitBranchCall(notify.Producer, at);
            EmitOwnedRecordHeap(notify.Arguments.Constructions.Sum(step => step.HeapWords), 1);
            owner.EmitTuplePart(
                suffixSlot,
                1,
                1,
                YRegisterTag
            );
            EmitCallArgumentConstructions(
                notify.Arguments,
                -1,
                heapChecked: true,
                afterConstruction: () => owner.EmitSlotKills([suffixSlot, processedSlot])
            );
            at = EmitBranchCall(notify.Invoke, at);
            EmitCheckedMailboxReply(reply, temporary, at);
            EmitColumnMatchFailure(
                badQuery,
                found,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                badOpen,
                acquired,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
