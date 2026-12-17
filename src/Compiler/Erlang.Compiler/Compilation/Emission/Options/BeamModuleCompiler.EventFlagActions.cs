using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool PlanActionPayloads(
            CursorFlow flow,
            Clause[] rows,
            CursorBlock entry,
            CursorBlock miss,
            Dictionary<Term, CursorBlock> exits
        )
        {
            if (rows.Length == 1)
            {
                return PlanActionTransform(
                    flow,
                    entry,
                    rows[0],
                    miss
                )
                    || PlanActionCleanup(
                        flow,
                        entry,
                        rows[0],
                        miss,
                        exits
                    );
            }

            return rows.Length == 2 ? PlanActionFlags(
                flow,
                rows,
                entry,
                miss,
                false
            ) || PlanProjectedAction(
                flow,
                rows,
                entry,
                miss,
                false
            )
                : PlanAlternativePayloads(
                    flow,
                    rows,
                    entry,
                    miss,
                    exits
                );
        }

        private bool PlanActionFlags(
            CursorFlow flow,
            Clause[] rows,
            CursorBlock entry,
            CursorBlock miss,
            bool checkedTuple
        )
        {
            if (rows is not [var high, var low]
                || ReadActionShape(high.Patterns[1]) is not { Alias: { } message, Members.Length: 0 } kind
                || ReadActionShape(low.Patterns[1]) is not { Alias: null, Members.Length: 0 } secondKind
                || !kind.Tag.Equals(secondKind.Tag) || kind.Width != secondKind.Width
                || ReadActionShape(high.Patterns[2]) is not { Alias: { } state, Members: [var branch, ..] } record
                || ReadActionShape(branch.Shape) is not
                {
                    Alias: { } basis, Members: [{ Shape: Erlang.Pattern.Literal { Value: Atom yes } } flag]
                } part
                || ReadActionShape(low.Patterns[2]) is not { Alias: { } original, Members: [.., var alternative] } other
                || !record.Tag.Equals(other.Tag) || record.Width != other.Width || branch.Index != alternative.Index
                || ReadActionShape(alternative.Shape) is not
                {
                    Alias: null, Members: [{ Shape: Erlang.Pattern.Literal { Value: Atom no } } tested]
                } check || !check.Tag.Equals(part.Tag) || check.Width != part.Width || flag.Index != tested.Index || yes.Equals(no)
                || high.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Call
                    {
                        Function: "send_after", Arguments: [
                        var delay, Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, var eventValue
                    ]
                    } timer, .., var output
                ]
                } body || !owner.ResolvesErlangBif(timer) || !owner.ResolvesErlangBif(self)
                || !TryFoldSourceConstant(delay, out var interval) || !TryFoldSourceConstant(eventValue, out var signal)
                || !DistinctBindings(message, state, basis))
            {
                return false;
            }

            var accepted = new CursorBlock { Incoming = other.Members.Length == 1 };
            var rejected = new CursorBlock { Incoming = true };
            entry.Emit = () =>
            {
                kind.Check(
                    this,
                    1,
                    miss.Label,
                    checkedTuple
                );
                record.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, branch.Index, 3);
                part.Check(this, 3, miss.Label);
                owner.EmitTuplePart(3, flag.Index, 4);
                if (accepted.Incoming)
                {
                    owner.EmitMembershipSelect(
                        4,
                        miss.Label,
                        new (Term Key, int Label)[]
                    {
                        (yes, accepted.Label),
                        (no, rejected.Label)
                    }.OrderBy(pair => (Atom)pair.Key, AtomDispatchOrder)
                    );
                }
                else
                {
                    owner.EmitAtomTest(4, yes.Name, rejected.Label);
                }
            };
            flow.Place(accepted);
            if (!PrepareAccepted())
            {
                return false;
            }
            flow.Place(rejected);

            return PrepareRejected();

            BeamSourceLocation StartTimer(int frame)
            {
                EmitFrameAllocation(frame + 1, frame);
                for (int i = frame; i >= 1; i--)
                {
                    SaveOutgoingX(i, frame - i);
                }

                EmitReceiverSelf(1);
                owner.EmitConstant(signal, 2);
                owner.EmitConstant(interval, 0);

                return EmitBranchCall(timer with
                {
                    Module = ErlangModuleNames.Module
                }, location);
            }

            bool PrepareAccepted()
            {
                int frame = record.Members.Length == 1 ? 3 : 4;
                IReadOnlyList<Expr> terms;
                if (frame == 3 && body.Items.Count == 2 && output is Expr.Tuple tuple)
                {
                    terms = tuple.Items;
                }
                else if (frame == 4 && body.Items.Count == 3 && output is Expr.Call call)
                {
                    terms = call.Arguments;
                }
                else
                {
                    return false;
                }

                if (terms is not [var first, var second, Expr.RecordUpdate change,
                    Expr.List { Tail: null, Items: [Expr.Tuple { Items: [var head, var middle, Expr.Variable last] }] }]
                    || last.Name != message.Name || !record.Matches(change)
                    || change.Fields is not [.., { Value: Expr.RecordUpdate { Fields: [var a, var b] } patch } replace]
                    || !part.Matches(patch) || a.Index >= b.Index
                    || ReadCheckedEventConstant(first) is not { } target || ReadCheckedEventConstant(second) is not { } next
                    || !TryFoldSourceConstant(head, out var eventTag) || !TryFoldSourceConstant(middle, out var category)
                    || !TryFoldSourceConstant(a.Value, out var x) || !TryFoldSourceConstant(b.Value, out var y))
                {
                    return false;
                }

                int words = part.Width + record.Width + 2 + 4 + ConsHeapWords;
                if (frame == 3 && change.Fields.Count == 1)
                {
                    accepted.Emit = () =>
                    {
                        StartTimer(frame);
                        EmitOwnedRecordHeap(words + 5, 0);
                        Patch(0);
                        EmitOwnedRecordUpdate(
                            record.Width,
                            YRegisterTag,
                            1,
                            0,
                            [(replace.Index, XRegisterTag, 0, null)],
                            operandType: TupleTypeBits
                        );
                        EventList(1);
                        owner.EmitTupleHeader(XRegisterTag, 4);
                        owner.LiteralOperand(target);
                        owner.LiteralOperand(next);
                        owner.Operand(XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                        owner.EmitFrameReturn(frame);
                    };

                    return true;
                }

                if (record.Members is not [_,
                    {
                        Shape: MapPattern
                        {
                            Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable receiver }]
                        }
                    } lookup, { Shape: Erlang.Pattern.Variable originalMap } field]
                    || body.Items[1] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] },
                        Value: Expr.Call acquire
                    } assignment || !MatchesVariables(acquire.Arguments, receiver)
                    || !DistinctBindings(
                        message,
                        state,
                        basis,
                        receiver,
                        originalMap,
                        value
                    )
                    || change.Fields is not [var write, _] || ReadActionMap(write.Value, originalMap, value.Name) is not { } edit
                    || output is not Expr.Call resume || !BindActionCall(ref acquire) || !BindActionCall(ref resume))
                {
                    return false;
                }

                var bad = ActionFailure(flow, assignment);
                var invalid = ActionMapError(edit.Change, 1, frame);
                accepted.Emit = () =>
                {
                    owner.EmitTuplePart(2, lookup.Index, 4);
                    EmitMapTest(4, miss.Label);
                    EmitKnownMapFields(
                        XRegisterTag,
                        4,
                        miss.Label,
                        (key, XRegisterTag, 4)
                    );
                    var at = StartTimer(frame);
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, frame - 1);
                    at = EmitBranchCall(acquire, at);
                    EmitDetailRecordTest(
                        0,
                        2,
                        tag,
                        bad.Label
                    );
                    owner.EmitTuplePart(
                        1,
                        field.Index,
                        1,
                        YRegisterTag
                    );
                    EmitMapTest(1, invalid.Label);
                    owner.EmitTuplePart(0, 1, 0);
                    EmitActionMap(
                        edit.Key,
                        1,
                        0,
                        0,
                        2
                    );
                    EmitOwnedRecordHeap(words, 1);
                    Patch(1);
                    EmitActionColumns(
                        change,
                        YRegisterTag,
                        1,
                        0,
                        (replace.Index, XRegisterTag, 1, TupleTypeBits),
                        (write.Index, XRegisterTag, 0, MapTypeBits)
                    );
                    EventList(3);
                    owner.EmitConstant(next, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    owner.EmitConstant(target, 0);
                    EmitRetiredBranch(resume, frame - 1, at);
                };
                flow.Place(invalid);

                return true;

                void EventList(int result)
                {
                    owner.EmitTupleHeader(XRegisterTag, 3, 1);
                    owner.LiteralOperand(eventTag);
                    owner.LiteralOperand(category);
                    owner.Operand(YRegisterTag, 2);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, result);
                }

                void Patch(int result) => EmitOwnedRecordUpdate(
                    part.Width,
                    YRegisterTag,
                    0,
                    result,
                    [(a.Index, 0, 0, x), (b.Index, 0, 0, y)]
                );
            }

            bool PrepareRejected()
            {
                if (low.Body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable prepared, Value: var value }, var send,
                    Expr.Match { Value: Expr.Call recover } result,
                    Expr.Call { Arguments: [var label, var detail, Expr.Variable retained] } finish
                ]
                    } || ReadCheckedEventConstant(label) is not { } target || !TryFoldSourceConstant(value, out var constant)
                    || !BindActionCall(ref recover) || !BindActionCall(ref finish))
                {
                    return false;
                }

                if (other.Members.Length == 1 && send is Expr.Call notify && MatchesVariables(notify.Arguments, prepared, original)
                    && result.Pattern is Erlang.Pattern.Variable next && next.Name == retained.Name
                    && DistinctBindings(original, prepared, next) && MatchesVariables(recover.Arguments, original)
                    && TryFoldSourceConstant(detail, out var mode) && BindActionCall(ref notify))
                {
                    rejected.Emit = () =>
                    {
                        var at = Notify(notify, 2);
                        ReloadOutgoingY(0, 0);
                        EmitRangeTrim(1, 0);
                        at = EmitBranchCall(recover, at);
                        owner.EmitConstant(mode, 1);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            2
                        );
                        owner.EmitConstant(target, 0);
                        EmitRetiredBranch(finish, 0, at);
                    };

                    return true;
                }

                if (other.Members is not [var first, _]
                    || ReadActionShape(first.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable channel } item] } context
                    || send is not Expr.Match { Pattern: Erlang.Pattern.Variable intermediate, Value: Expr.Call signalCall }
                    || !MatchesVariables(signalCall.Arguments, prepared, original) || !BindActionCall(ref signalCall)
                    || result.Pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable resultLeft, Erlang.Pattern.Variable resultRight] }
                    || !MatchesVariables(recover.Arguments, intermediate, channel) || detail is not Expr.Variable reply
                    || resultLeft.Name != reply.Name || resultRight.Name != retained.Name
                    || !DistinctBindings(
                        original,
                        channel,
                        prepared,
                        intermediate,
                        resultLeft,
                        resultRight
                    ))
                {
                    return false;
                }

                var failed = ActionFailure(flow, result);
                rejected.Emit = () =>
                {
                    owner.EmitTuplePart(2, first.Index, 3);
                    context.Check(this, 3, miss.Label);
                    owner.EmitAtomTest(4, no.Name, miss.Label);
                    var at = Notify(signalCall, 3);
                    owner.EmitTuplePart(
                        0,
                        item.Index,
                        1,
                        YRegisterTag
                    );
                    EmitRangeTrim(1, 0);
                    at = EmitBranchCall(recover, at);
                    owner.EmitTupleCheck(0, 2, failed.Label);
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitTuplePart(0, 1, 2);
                    owner.EmitConstant(target, 0);
                    EmitRetiredBranch(finish, 0, at);
                };

                return true;

                BeamSourceLocation Notify(Expr.Call call, int saved)
                {
                    EmitFrameAllocation(saved + 1, 1);
                    SaveOutgoingX(saved, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(constant, 0);

                    return EmitBranchCall(call, location);
                }
            }
        }
    }
}
