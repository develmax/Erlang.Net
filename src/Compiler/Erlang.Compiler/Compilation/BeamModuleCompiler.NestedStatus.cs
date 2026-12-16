using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedStatusPlan(
            Atom Envelope,
            Atom Progress,
            Atom Cancel,
            Atom Begin,
            Atom End,
            Atom Accepted,
            Atom Finished
        );

        private static Expr SkipInertPrefix(Expr expression)
        {
            if (expression is Expr.Sequence { Items.Count: > 0 } sequence && sequence.Items.SkipLast(1).All(item => item is Expr.Literal))
            {
                return sequence.Items[^1];
            }

            return expression;
        }

        private static NestedStatusPlan? ReadNestedStatusReceive(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable id, Erlang.Pattern.Variable kind, Erlang.Pattern.Variable parent], Body: var body }
            ] || !DistinctBindings(id, kind, parent) || SkipInertPrefix(body) is not Expr.Receive
            {
                Timeout: null, After: null, Clauses: [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                                Erlang.Pattern.Literal { Value: Atom envelope }, Erlang.Pattern.Variable firstId,
                                Erlang.Pattern.Tuple
                        {
                            Items: [
                                    Erlang.Pattern.Literal { Value: Atom progress }, Erlang.Pattern.Variable phase, Erlang.Pattern.Variable first
                                ]
                        }
                            ]
                    }], Body: var accepted
                },
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable check, Right: Expr.Literal { Value: Atom start }
                    },
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                                Erlang.Pattern.Literal { Value: Atom e2 }, Erlang.Pattern.Variable secondId,
                                Erlang.Pattern.Tuple
                        {
                            Items: [
                                    Erlang.Pattern.Literal { Value: Atom p2 }, Erlang.Pattern.Literal { Value: Atom end }, Erlang.Pattern.Variable second
                                ]
                        }
                            ]
                    }], Body: var finished
                },
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom stop }
                    },
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                                Erlang.Pattern.Literal { Value: Atom e3 }, Erlang.Pattern.Variable thirdId,
                                Erlang.Pattern.Tuple
                        {
                            Items: [
                                    Erlang.Pattern.Literal { Value: Atom cancel }, Erlang.Pattern.Variable third
                                ]
                        }
                            ]
                    }], Body: var rejected
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                                Erlang.Pattern.Literal { Value: Atom e4 }, Erlang.Pattern.Variable fourthId,
                                Erlang.Pattern.Tuple
                        {
                            Items: [
                                    Erlang.Pattern.Literal { Value: Atom c2 }, Erlang.Pattern.Variable fourth
                                ]
                        }
                            ]
                    }], Body: var propagated
                }
                    ]
            } || !envelope.Equals(e2) || !envelope.Equals(e3) || !envelope.Equals(e4)
                || !progress.Equals(p2) || !end.Equals(stop) || start.Equals(end) || !cancel.Equals(c2)
                || firstId.Name != id.Name || secondId.Name != parent.Name || thirdId.Name != id.Name || fourthId.Name != parent.Name
                || phase.Name != kind.Name || check.Name != kind.Name || tested.Name != kind.Name
                || !DistinctBindings(
                    id,
                    kind,
                    parent,
                    first
                ) || !DistinctBindings(
                    id,
                    kind,
                    parent,
                    second
                )
                || !DistinctBindings(
                    id,
                    kind,
                    parent,
                    third
                ) || !DistinctBindings(
                    id,
                    kind,
                    parent,
                    fourth
                )
                || SkipInertPrefix(accepted) is not Expr.Tuple { Items: [Expr.Literal { Value: Atom ok }, Expr.Variable a] }
                || SkipInertPrefix(finished) is not Expr.Tuple { Items: [Expr.Literal { Value: Atom done }, Expr.Variable b] }
                || SkipInertPrefix(rejected) is not Expr.Tuple { Items: [Expr.Literal { Value: Atom c3 }, Expr.Variable c] }
                || SkipInertPrefix(propagated) is not Expr.Tuple
                {
                    Items: [
                    Expr.Literal { Value: Atom completed }, Expr.Tuple { Items: [Expr.Literal { Value: Atom c4 }, Expr.Variable d] }
                ]
                } || !done.Equals(completed) || !cancel.Equals(c3) || !cancel.Equals(c4)
                || first.Name != a.Name || second.Name != b.Name || third.Name != c.Name || fourth.Name != d.Name)
            {
                return null;
            }

            return new NestedStatusPlan(
                envelope,
                progress,
                cancel,
                start,
                end,
                ok,
                done
            );
        }

        private bool TryEmitNestedStatusReceive(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadNestedStatusReceive(function) is not { } plan)
            {
                return false;
            }

            var types = Enumerable.Range(0, 3).Select(index => ReadForwardedInputKinds(function, index)).ToArray();

            void Slot(int index)
            {
                int type = types[index];
                if (type == 0)
                {
                    owner.Operand(YRegisterTag, 2 - index);
                }
                else
                {
                    owner.EmitTypedRegister(
                        2 - index,
                        type,
                        type == IntegerTypeBits ? 0 : null,
                        registerTag: YRegisterTag
                    );
                }
            }

            void Compare(int register, int index, int fail)
            {
                owner.Op(ExactEqualTest, LabelTag, fail);
                owner.Operand(XRegisterTag, register);
                Slot(index);
            }

            void Guard(Atom phase, int fail)
            {
                owner.Op(ExactEqualTest, LabelTag, fail);
                Slot(1);
                owner.LiteralOperand(phase);
            }

            void ReturnPair(Atom atom)
            {
                EmitOwnedRecordHeap(3, 1);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(atom);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(3);
            }

            int scan = Label();
            int progress = Label();
            int terminal = Label();
            int cancel = Label();
            int parent = Label();
            int done = Label();
            int skip = Label();
            int wait = Label();
            EmitBranchFrame(3, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                plan.Envelope,
                3
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitTupleArityDispatch(skip, [(2, cancel), (3, progress)]);
            Mark(progress);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitAtomTest(2, plan.Progress.Name, skip);
            Compare(1, 0, terminal);
            Compare(3, 1, terminal);
            ReturnPair(plan.Accepted);

            Mark(terminal);
            owner.EmitAtomTest(3, plan.End.Name, skip);
            Compare(1, 2, skip);
            Guard(plan.Begin, skip);
            JumpTo(done);

            Mark(cancel);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, plan.Cancel.Name, skip);
            Compare(1, 0, parent);
            Guard(plan.End, parent);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(3);
            Mark(parent);
            Compare(1, 2, skip);
            Mark(done);
            ReturnPair(plan.Finished);
            EmitWaitEdges(scan, skip, wait);

            return true;
        }

        private bool TryEmitNestedStatusConsumer(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable id, Erlang.Pattern.Variable parent, Erlang.Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable firstId, Expr.Literal { Value: Atom begin }, Expr.Variable firstParent
                        ]
                        } first,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom done }, Erlang.Pattern.Variable detail
                                ]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal status, Expr.Variable data, Expr.Variable retained] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable message
                                ]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Variable selected, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                                Erlang.Pattern.Literal { Value: Atom direct }, Erlang.Pattern.Variable payload
                                            ]
                                    }], Body: Expr.Call forward
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                                Erlang.Pattern.Literal { Value: Atom complex }, Erlang.Pattern.Variable item
                                            ]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                                Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable next, Value: Expr.Call
                                            {
                                                Arguments: [Expr.Literal mode, ..]
                                            } update
                                        },
                                                Expr.Case
                                        {
                                            Value: Expr.Call
                                            {
                                                Module: null, DynamicRemote: false, Arguments: [
                                                        Expr.Variable secondId, Expr.Literal { Value: Atom end }, Expr.Variable secondParent
                                                    ]
                                            } second, Clauses.Count: >= 2
                                        } decision
                                            ]
                                    }
                                }
                                    ]
                            } choice
                        }
                        ]
                    }
                }
            ] || !DistinctBindings(
                id,
                parent,
                state,
                detail
            )
                || !DistinctBindings(
                    id,
                    parent,
                    state,
                    message,
                    payload
                )
                || !DistinctBindings(
                    id,
                    parent,
                    state,
                    message,
                    item,
                    next
                )
                || firstId.Name != id.Name || firstParent.Name != parent.Name || secondId.Name != id.Name || secondParent.Name != parent.Name
                || detail.Name != data.Name || retained.Name != state.Name || selected.Name != message.Name || direct.Equals(complex)
                || !MatchesVariables(
                    forward.Arguments,
                    id,
                    payload,
                    state
                )
                || !MatchesVariables(
                    update.Arguments.Skip(1).ToArray(),
                    id,
                    item,
                    state
                )
                || !TryResolveOrdinaryCallTarget(forward, out var plain) || !TryResolveOrdinaryCallTarget(update, out var module)
                || first.Function != second.Function || !localFunctions.TryGetValue((first.Function, 3), out var source)
                || owner.IsDeclaredNative((source.Name, source.Arity)) || ReadNestedStatusReceive(source) is not { } plan
                || !plan.Begin.Equals(begin) || !plan.End.Equals(end) || !plan.Accepted.Equals(ok)
                || !plan.Finished.Equals(done) || ok.Equals(done))
            {
                return false;
            }

            var actions = new SortedDictionary<Atom, (EntryCall Call, Term Tag)>(AtomDispatchOrder);
            foreach (var branch in decision.Clauses)
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom action }, Erlang.Pattern.Variable result
                        ]
                        }], Body: Expr.Call { Arguments: [Expr.Literal tag, ..] } tail
                    } || !DistinctBindings(
                        id,
                        parent,
                        state,
                        message,
                        item,
                        next,
                        result
                    )
                    || !MatchesVariables(
                        tail.Arguments.Skip(1).ToArray(),
                        id,
                        item,
                        result,
                        next
                    )
                    || !TryResolveOrdinaryCallTarget(tail, out var target)
                    || !actions.TryAdd(action, (new EntryCall(
                        tail,
                        target,
                        [],
                        []
                    ), tag.Value)))
                {
                    return false;
                }
            }

            // The first phase excludes the guarded cancellation edge. A parent
            // cancellation still reaches the second case, so retain its case_end.
            int handle = Label();
            var alternatives = actions.Reverse().Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
            int passthrough = Label();
            int finish = Label();
            int unknown = Label();
            int malformed = Label();
            EmitBranchFrame(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(begin, 1);
            var previous = EmitBranchCall(first, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(1, ok.Name, finish);
            EmitTupleArityGuard(0, 2, malformed);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 0);
            EmitAtomMatrixSelection(1, malformed, new[] { (direct, passthrough), (complex, handle) }
                .OrderBy(pair => pair.Item1, AtomDispatchOrder));
            Mark(handle);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(3, 1);
            EmitFrameInitialization(1, 2);
            owner.EmitConstant(mode.Value, 0);
            previous = EmitBranchCall(update with { Module = module }, previous);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(end, 1);
            previous = EmitBranchCall(second, previous);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(
                1,
                unknown,
                alternatives.Reverse().Select(arm => (arm.Key, arm.Label)),
                AtomTypeBits
            );
            foreach (var arm in alternatives)
            {
                Mark(arm.Label);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(2, 4);
                ReloadOutgoingY(3, 1);
                owner.EmitConstant(arm.Value.Tag, 0);
                EmitPreparedFrameTail(arm.Value.Call, previous, 4);
            }
            Mark(passthrough);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(3, 0);
            EmitPreparedFrameTail(new EntryCall(
                forward,
                plain,
                [],
                []
            ), previous, 4);
            Mark(finish);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(status.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(4);
            Mark(unknown);
            var failure = CaseSourceLocation(decision);
            EmitCaseEnd(failure == owner.lastEmittedLine ? null : failure);
            Mark(malformed);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
