using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MonitorReplyPlan(
            Atom Tag,
            Atom Kind,
            Term Failure,
            Expr.Call Cleanup,
            Term Options,
            Atom Match,
            Term Prefix,
            bool Spawn
        );

        private MonitorReplyPlan? ReadMonitorReply(
            Expr.Receive receive,
            Erlang.Pattern.Variable reference,
            Erlang.Pattern.Variable? child,
            Erlang.Pattern.Variable[] visible
        )
        {
            if (receive is not
                {
                    Timeout: null, After: null, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var first, var second] }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Call
                            {
                                Function: AutoImportNames.Demonitor,
                                Arguments: [Expr.Variable token, var options]
                            } cleanup, var result]
                        }
                    },
                    { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Tuple { Items: [Expr.Literal failed, Expr.Variable same] } }]
                }
                || !TryReadPatternAlias(alias, out var message, out var shape)
                || shape is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom down },
                    Erlang.Pattern.Variable matched, Erlang.Pattern.Literal { Value: Atom kind }, var a, var b]
                }
                || !IsWildcard(a) || !IsWildcard(b) || !DistinctBindings([.. visible, message]) || message.Name != same.Name
                || matched.Name != reference.Name || token.Name != reference.Name || !owner.ResolvesErlangBif(cleanup)
                || !TryFoldSourceConstant(options, out var value))
            {
                return null;
            }

            if (child is null)
            {
                if (first is not Erlang.Pattern.Literal { Value: Atom key } || second is not Erlang.Pattern.Variable variable
                    || !DistinctBindings([.. visible, variable]) || result is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable returned] }
                    || returned.Name != variable.Name)
                {
                    return null;
                }

                return new(
                    down,
                    kind,
                    failed.Value,
                    cleanup,
                    value,
                    key,
                    tag.Value,
                    false
                );
            }

            if (first is not Erlang.Pattern.Variable item || second is not Erlang.Pattern.Variable pid || pid.Name != child.Name
                || !DistinctBindings([.. visible, item]) || result is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Variable subject, Right: Expr.Literal { Value: Atom selected }
                        },
                        Body: Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable process] }
                    },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable original }]
                }
                || original.Name != item.Name || subject.Name != item.Name || process.Name != child.Name)
            {
                return null;
            }

            return new(
                down,
                kind,
                failed.Value,
                cleanup,
                value,
                selected,
                prefix.Value,
                true
            );
        }

        private void EmitMonitorReply(MonitorReplyPlan plan)
        {
            int frame = plan.Spawn ? 3 : 2;
            int reference = plan.Spawn ? 0 : 1;
            int saved = plan.Spawn ? 2 : 0;
            int scan = Label();
            int signal = Label();
            int reply = Label();
            int direct = plan.Spawn ? Label() : 0;
            int skip = Label();
            int wait = Label();
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, reply), (5, signal)]);
            Mark(signal);
            for (int i = 0; i < 3; ++i)
            {
                owner.EmitTuplePart(0, i, 1 + i);
            }
            owner.EmitAtomTest(1, plan.Tag.Name, skip);
            owner.EmitAtomTest(3, plan.Kind.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTypedRegister(reference, ReferenceTypeBits, registerTag: YRegisterTag);
            EmitOwnedRecordHeap(3, 1);
            owner.Op(ReceiveMarkerClear, YRegisterTag, reference);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Failure);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
            Mark(reply);
            owner.EmitTuplePart(0, plan.Spawn ? 1 : 0, 1);
            if (plan.Spawn)
            {
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTypedRegister(1, PidTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.EmitAtomTest(1, plan.Match.Name, skip);
            }

            SaveOutgoingX(0, saved);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(plan.Options, 1);
            ReloadOutgoingY(reference, 0);
            EmitBranchCall(plan.Cleanup with { Module = ErlangModuleNames.Module }, location);
            if (!plan.Spawn)
            {
                EmitOwnedRecordHeap(3, 0);
            }
            owner.Op(ReceiveMarkerClear, YRegisterTag, reference);
            owner.EmitTuplePart(
                saved,
                plan.Spawn ? 0 : 1,
                0,
                YRegisterTag
            );
            if (plan.Spawn)
            {
                owner.EmitAtomTest(0, plan.Match.Name, direct);
                EmitOwnedRecordHeap(3, 0);
            }
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Prefix);
            owner.Operand(plan.Spawn ? YRegisterTag : XRegisterTag, plan.Spawn ? 1 : 0);
            owner.EmitFrameReturn(frame);
            if (plan.Spawn)
            {
                Mark(direct);
                owner.EmitFrameReturn(frame);
            }
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
        }

        private bool TryEmitMonitorReplies(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !owner.ReceiveOptimizationEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: var parameters, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match first, var second, Expr.Receive receive]
                    }
                }]
                || parameters.Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            if (parameters is [Erlang.Pattern.Variable receiver]
                && first is
                {
                    Pattern: Erlang.Pattern.Variable refVar, Value: Expr.Call
                    {
                        Function: AutoImportNames.Monitor,
                        Arguments: [Expr.Literal { Value: Atom kind }, Expr.Variable target]
                    } monitor
                }
                && second is Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable to,
                    Right: Expr.Tuple { Items: [Expr.Literal key, Expr.Call who] }
                } send
                && DistinctBindings(receiver, refVar) && target.Name == receiver.Name && to.Name == receiver.Name
                && IsReceiverSelf(who) && owner.ResolvesErlangBif(monitor)
                && ReadMonitorReply(
                    receive,
                    refVar,
                    null,
                    [receiver, refVar]
                ) is { } ordinary)
            {
                EmitFrameAllocation(1, 2);
                SaveOutgoingX(0, 1);
                owner.Op(ReceiveMarkerReserve, YRegisterTag, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(kind, 0);
                var at = EmitBranchCall(monitor with { Module = ErlangModuleNames.Module }, location);
                EmitOwnedRecordHeap(3, 1);
                EmitReceiverSelf(1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(key.Value);
                owner.Operand(XRegisterTag, 1);
                owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitSlotKills([0]);
                EmitMessageSource(send, at);
                EmitMonitorReply(ordinary);

                return true;
            }

            var inputs = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (first is not { Pattern: Erlang.Pattern.Variable parent, Value: Expr.Call self }
                || !IsReceiverSelf(self) || second is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable child, Erlang.Pattern.Variable reference] },
                    Value: Expr.Call
                    {
                        Function: AutoImportNames.SpawnMonitor, Arguments: [Expr.Fun
                        {
                            SelfName: null,
                            Clauses: [{ Patterns: [], Guard: null, Body: Expr.Call consumer }]
                        } closure]
                    } spawn
                }
                || !DistinctBindings([.. inputs, parent, child, reference])
                || !MatchesVariables(consumer.Arguments, [parent, .. inputs])
                || !TryResolveOrdinaryCallTarget(consumer, out _) || !owner.ResolvesErlangBif(spawn)
                || ReadMonitorReply(
                    receive,
                    reference,
                    child,
                    [.. inputs, parent, child, reference]
                ) is not { } monitored)
            {
                return false;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 3);
            owner.EmitClosureHeap(inputs.Length + 1, inputs.Length, 1);
            EmitFrameInitialization(0, 2);
            EmitReceiverSelf(inputs.Length);
            var registers = inputs.Append(parent).Select((v, i) => (v.Name, i))
                .ToDictionary(pair => pair.Name, pair => pair.i, StringComparer.Ordinal);
            var previous = entryCaptureOrder;
            try
            {
                entryCaptureOrder = registers;
                EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
            }
            finally
            {
                entryCaptureOrder = previous;
            }

            owner.Op(ReceiveMarkerReserve, YRegisterTag, 2);
            EmitBranchCall(spawn with { Module = ErlangModuleNames.Module }, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            owner.Op(ReceiveMarkerBind, YRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            EmitMonitorReply(monitored);

            return true;
        }
    }
}
