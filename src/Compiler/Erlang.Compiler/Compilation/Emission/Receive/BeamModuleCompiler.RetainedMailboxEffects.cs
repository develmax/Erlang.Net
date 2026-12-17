using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The destination survives an effect because it is matched again
        // inside receive. Keep only that binding, and do all matching in X
        // registers before committing to a message.
        private bool TryEmitRetainedMailboxEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !owner.ReceiveOptimizationEnabled
                || owner.receiveScratchRegisters is not null || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable peer],
                        Body: Expr.Sequence
                        {
                            Items: [
                            var effect, .., Expr.Receive { Timeout: null, After: null, Clauses: [var reply] }
                        ] and var steps
                        }
                    }
                ] || IsWildcard(peer) || PlanRetainedMailboxReply(reply, peer) is not { } match)
            {
                return false;
            }

            if (effect is Expr.Match { Pattern: var discarded, Value: var action } && IsEffectWildcard(discarded))
            {
                effect = action;
            }

            var following = new List<EntryCall>();
            foreach (var next in steps.Skip(1).SkipLast(1))
            {
                if (ReadSavedLeadingEffect(next, peer) is not { } callPlan)
                {
                    return false;
                }

                following.Add(callPlan);
            }

            var previous = location;
            if (effect is Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable recipient } send
                && recipient.Name == peer.Name
                && ReadCallArgumentConstructions(
                    [send.Left, send.Right],
                    result: -1,
                    saved: new Dictionary<string, int> { [peer.Name] = 0 },
                    inputs: new Dictionary<string, int>(),
                    isSelf: IsReceiverSelf
                ) is { } plan)
            {
                EmitFrameAllocation(1, 1, plan.Constructions.Sum(step => step.HeapWords));
                SaveOutgoingX(0, 0);
                EmitCallArgumentConstructions(plan, -1, heapChecked: true);
                owner.EmitArithmeticLine(send.SourceLine, ref previous);
                owner.instructions.WriteByte(Send);
            }
            else if (effect is Expr.Call call
                && ReadEntryCall(call, [peer.Name]) is { } invoke)
            {
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                EmitEntryCall(invoke);
                previous = CallLocation(call, previous);
            }
            else
            {
                return false;
            }

            foreach (var step in following)
            {
                owner.EmitOrderedTailMoves(step.Moves, step.Constants, step.SavedInputs);
                previous = EmitBranchCall(step.Call with
                {
                    Module = step.Module
                }, previous);
            }

            int loop = Label();
            int skip = Label();
            int wait = Label();
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            match(skip, previous);
            EmitWaitEdges(loop, skip, wait);

            return true;
        }

        private Action<int, BeamSourceLocation>? PlanRetainedMailboxReply(Clause row, Erlang.Pattern.Variable peer)
        {
            if (row is
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom eventTag }, Erlang.Pattern.Variable observed
                    ]
                    }], Body: Expr.Call action
                }
                && observed.Name == peer.Name
                && ReadEntryCall(action, [], allowControlTransfer: true) is { } finish)
            {
                return (skip, previous) =>
                {
                    EmitDetailRecordTest(
                        0,
                        2,
                        eventTag,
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
                    EmitEntryCallArguments(finish);
                    EmitPreparedFrameTail(finish, previous, 1);
                };
            }

            if (row is
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable sender, Erlang.Pattern.Variable reason
                    ]
                    }],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable test, Right: var rejected },
                    Body: Expr.Call tail
                }
                && sender.Name == peer.Name && DistinctBindings(peer, reason) && test.Name == reason.Name
                && AttributeLiteral.TryNormalizeConstant(rejected, out Term value)
                && ReadEntryCall(tail, [], allowControlTransfer: true) is { } transfer)
            {
                return (skip, previous) =>
                {
                    EmitDetailRecordTest(
                        0,
                        3,
                        tag,
                        skip
                    );
                    owner.EmitTuplePart(0, 1, 1);
                    owner.EmitTuplePart(0, 2, 0);
                    EmitReceiveCompare(
                        1,
                        0,
                        skip,
                        false
                    );
                    owner.Op(ExactNotEqualTest, LabelTag, skip);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(value);
                    owner.instructions.WriteByte(RemoveMessage);
                    EmitEntryCallArguments(transfer);
                    EmitPreparedFrameTail(transfer, previous, 1);
                };
            }

            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable source,
                        Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom nested },
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Literal prefix], Tail: Erlang.Pattern.Variable rest }
                        ]
                        }
                    ]
                    }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable result] }
                }
                || source.Name != peer.Name || !DistinctBindings(peer, rest) || result.Name != rest.Name)
            {
                return null;
            }

            return (skip, _) =>
            {
                EmitTupleShapeTest(
                    XRegisterTag,
                    0,
                    2,
                    skip
                );
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitDetailRecordTest(
                    0,
                    2,
                    nested,
                    skip
                );
                owner.EmitTuplePart(0, 1, 0);
                EmitProjectList(
                    0,
                    2,
                    0,
                    skip
                );
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(prefix.Value);
                EmitReceiveCompare(
                    1,
                    0,
                    skip,
                    false
                );
                EmitOwnedRecordHeap(3, 1);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(wrapper.Name)), (XRegisterTag, 0));
                owner.EmitFrameReturn(1);
            };
        }
    }
}
