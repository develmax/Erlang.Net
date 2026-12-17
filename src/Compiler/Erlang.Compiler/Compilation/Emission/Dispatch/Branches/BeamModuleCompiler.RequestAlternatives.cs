using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool PlanRequestAlternatives(CursorFlow flow, Clause[] pairs, CursorBlock miss)
        {
            var requests = new SortedDictionary<Atom, (Clause Source, CursorBlock Block, Erlang.Pattern.Variable Sender, Erlang.Pattern.Variable Item)>(
                AtomDispatchOrder);
            foreach (var pair in pairs)
            {
                if (pair.Patterns[0] is not Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable sender] }
                    || ReadActionShape(pair.Patterns[1]) is not
                    {
                        Width: 2, Alias: null, Members: [{ Shape: Erlang.Pattern.Variable item }]
                    } product || !DistinctBindings(sender, item)
                    || !requests.TryAdd(product.Tag, (pair, new CursorBlock { Incoming = true }, sender, item)))
                {
                    return false;
                }
            }

            flow.Place(new CursorBlock(() =>
            {
                owner.Op(TestArity, LabelTag, miss.Label);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(1, 0, 4);
                owner.EmitTuplePart(1, 1, 5);
                owner.EmitMembershipSelect(4, miss.Label, requests.Select(item => ((Term)item.Key, item.Value.Block.Label)));
            }));
            foreach (var (row, branch, sender, payload) in requests.Values.Reverse())
            {
                flow.Place(branch);
                if (row.Patterns[2] is Erlang.Pattern.Variable state && DistinctBindings(sender, payload, state)
                    && row.Body is Expr.Try
                    {
                        Clauses.Count: 0, After: null,
                        Body: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable to, var detail, Expr.Variable arg] } send,
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var stack]
                                }],
                                Body: Expr.Call
                                {
                                    Arguments: [var selector, Expr.Variable retained,
                                Expr.List
                                    {
                                        Tail: null, Items: [Expr.Tuple
                                        {
                                            Items: [var tag, Expr.Variable target, Expr.Variable error]
                                        }]
                                    }]
                                } recover
                            }]
                    } && IsWildcard(stack) && DistinctBindings(
                        sender,
                        payload,
                        state,
                        reason
                    )
                    && input.Name == payload.Name && to.Name == sender.Name && arg.Name == state.Name
                    && retained.Name == state.Name && target.Name == sender.Name && error.Name == reason.Name
                    && ReadCheckedEventConstant(detail) is { } mode && ReadCheckedEventConstant(selector) is { } fallback
                    && TryFoldSourceConstant(tag, out var result) && BindActionCall(ref send) && BindActionCall(ref recover))
                {
                    var handler = new CursorBlock { Incoming = true };
                    var propagate = new CursorBlock { Incoming = true };
                    branch.Emit = () =>
                    {
                        EmitFrameAllocation(6, 3);
                        SaveOutgoingX(3, 0);
                        SaveOutgoingX(2, 1);
                        owner.Op(TryEnter, YRegisterTag, 2);
                        owner.Operand(LabelTag, handler.Label);
                        owner.MoveRegister(
                            XRegisterTag,
                            3,
                            XRegisterTag,
                            1
                        );
                        owner.MoveRegister(
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            3
                        );
                        owner.EmitConstant(mode, 2);
                        owner.MoveToX0(XRegisterTag, 5);
                        EmitBranchCall(send, location);
                        owner.Op(TryEnd, YRegisterTag, 2);
                        owner.EmitFrameReturn(3);
                    };
                    handler.Emit = () =>
                    {
                        EmitCaughtClass(2, kind, propagate.Label);
                        EmitOwnedRecordHeap(4 + ConsHeapWords, 2);
                        owner.EmitTupleHeader(XRegisterTag, 3);
                        owner.LiteralOperand(result);
                        owner.Operand(YRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
                        ReloadOutgoingY(1, 1);
                        owner.EmitConstant(fallback, 0);
                        EmitRetiredBranch(recover, 3, CallLocation(send, location));
                    };
                    propagate.Emit = () =>
                    {
                        owner.Op(Raise, XRegisterTag, 2);
                        owner.Operand(XRegisterTag, 1);
                    };
                    flow.Place(handler);
                    flow.Place(propagate);
                }
                else if (!PlanRequestRelease(
                    flow,
                    branch,
                    row,
                    miss,
                    sender,
                    payload
                ))
                {
                    return false;
                }
            }

            return true;
        }

        private bool PlanRequestRelease(
            CursorFlow flow,
            CursorBlock branch,
            Clause row,
            CursorBlock miss,
            Erlang.Pattern.Variable sender,
            Erlang.Pattern.Variable payload
        )
        {
            if (ReadActionShape(row.Patterns[2]) is not { Alias: { } state, Members: [var control, { Shape: Erlang.Pattern.Variable prior } target] } record
                || ReadActionShape(control.Shape) is not
                {
                    Alias: null, Members: [{ Shape: Erlang.Pattern.Variable callback } module, { Shape: AliasPattern product } outer]
                } environment || !TryReadPatternAlias(product, out var whole, out var pair)
                || pair is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable socket] }
                || !DistinctBindings(
                    sender,
                    payload,
                    state,
                    prior,
                    callback,
                    whole,
                    socket
                )
                || !IndependentVariables(
                    [ignored],
                    sender,
                    payload,
                    state,
                    prior,
                    callback,
                    whole,
                    socket
                )
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, var opts] } configure,
                    Expr.Call
                    {
                        DynamicRemote: true, Arguments: [
                        Expr.Variable receiver, Expr.Literal { Value: Atom action }, Expr.List { Tail: null, Items: var args }
                    ]
                    } transfer,
                    Expr.Tuple
                    {
                        Items: [var exit, var reason, Expr.Tuple
                        {
                            Items: [var reply, Expr.Variable client, Expr.Tuple { Items: [var key, Expr.Variable result] }]
                        }, Expr.RecordUpdate
                        {
                            Fields: [
                            { Value: Expr.RecordUpdate { Fields: [var flag] } update } field
                    ]
                        } change]
                    }
                ]
                } || !record.Matches(change) || !IsEventUpdate(update, prior)
                || first.Name != callback.Name || second.Name != socket.Name || receiver.Name != callback.Name
                || !MatchesVariables(args, socket, payload) || client.Name != sender.Name || result.Name != whole.Name
                || !TryFoldSourceConstant(opts, out var options) || !TryFoldSourceConstant(exit, out var stop)
                || !TryFoldSourceConstant(reason, out var error) || !TryFoldSourceConstant(reply, out var category)
                || !TryFoldSourceConstant(key, out var response) || !TryFoldSourceConstant(flag.Value, out var value)
                || !BindActionCall(ref configure))
            {
                return false;
            }

            var failed = ActionFailure(flow, update, 0);
            branch.Emit = () =>
            {
                record.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, control.Index, 4);
                environment.Check(this, 4, miss.Label);
                owner.EmitTuplePart(4, outer.Index, 6);
                owner.EmitTupleCheck(6, 2, miss.Label);
                EmitFrameAllocation(7, 6);
                SaveOutgoingX(6, 2);
                SaveOutgoingX(5, 3);
                SaveOutgoingX(3, 4);
                SaveOutgoingX(2, 5);
                EmitSavedTupleField(
                    XRegisterTag,
                    6,
                    1,
                    1
                );
                EmitSavedTupleField(
                    XRegisterTag,
                    4,
                    module.Index,
                    0
                );
                ReloadOutgoingY(1, 1);
                owner.EmitConstant(options, 2);
                ReloadOutgoingY(0, 0);
                var at = EmitBranchCall(configure, location);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(3, 1);
                owner.EmitConstant(action, 3);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(3, 3);
                owner.EmitCallLine(transfer, at);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(
                    2,
                    target.Index,
                    0,
                    YRegisterTag
                );
                EmitDetailRecordTest(
                    0,
                    update.Arity,
                    Term.A(update.Name),
                    failed.Label
                );
                EmitOwnedRecordHeap(update.Arity + record.Width + 2 + 3 + 4 + 5, 1);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    XRegisterTag,
                    0,
                    0,
                    [(flag.Index, 0, 0, value)]
                );
                EmitOwnedRecordUpdate(
                    record.Width,
                    YRegisterTag,
                    2,
                    0,
                    [(field.Index, XRegisterTag, 0, null)],
                    operandType: TupleTypeBits
                );
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(response);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(category);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(stop);
                owner.LiteralOperand(error);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(3);
            };

            return true;
        }

        private bool PlanActionReset(CursorFlow flow, Clause row)
        {
            if (row.Patterns[2] is not Erlang.Pattern.Variable input || IsWildcard(input)
                || row.Body is not Expr.Sequence { Items: [Expr.Match bind, var result] })
            {
                return false;
            }

            var sender = row.Patterns[0] is Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable item] } ? item : null;
            Expr.Match select;
            Erlang.Pattern.Variable state;
            Pattern shape;
            Expr.RecordUpdate change;
            Expr.Call? next = null;
            Term head;
            Term target;
            Term? extra = null;
            var scoped = new List<Erlang.Pattern.Variable> { input };
            if (sender is not null)
            {
                scoped.Add(sender);
            }

            if (bind is
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [AliasPattern alias, Erlang.Pattern.Variable actions] }
                }
                && TryReadPatternAlias(alias, out state, out shape)
                && result is Expr.Call { Arguments: [var prefix, var mode, Expr.RecordUpdate update, Expr.Variable tail] } resume
                && tail.Name == actions.Name && BindActionCall(ref resume)
                && ReadCheckedEventConstant(prefix) is { } first && ReadCheckedEventConstant(mode) is { } second)
            {
                scoped.Add(actions);
                next = resume;
                select = bind;
                change = update;
                head = first;
                target = second;
            }
            else if (bind is { Pattern: Erlang.Pattern.Variable name, Value: Expr.Match capture }
                && result is Expr.Tuple { Items: [var tag, var destination, Expr.RecordUpdate replacement, var suffix] }
                && ReadCheckedEventConstant(tag) is { } key && ReadCheckedEventConstant(destination) is { } value
                && TryFoldSourceConstant(suffix, out var fixedTail))
            {
                state = name;
                shape = capture.Pattern;
                select = capture;
                change = replacement;
                head = key;
                target = value;
                extra = fixedTail;
            }
            else
            {
                return false;
            }

            if (ReadActionShape(shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable ownerValue } column] } record
                || select.Value is not Expr.Call read || !MatchesVariables(read.Arguments, input)
                || !DistinctBindings([.. scoped, state, ownerValue]) || !BindActionCall(ref read)
                || !record.Matches(change, state) || change.Fields is not
                [
                { Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Tuple { Items: [var prefixValue, var source] } pair } element] } nested } field
                ] || !IsEventUpdate(nested, ownerValue) || !TryFoldSourceConstant(prefixValue, out var marker)
                || sender is not null && (source is not Expr.Variable data || sender.Name != data.Name))
            {
                return false;
            }

            Term? constant = null;
            if (sender is null && !TryFoldSourceConstant(pair, out constant))
            {
                return false;
            }

            int frame = sender is null ? 0 : 1;
            int stateReg = next is null ? 0 : 1;
            int member = stateReg + 1;
            var invalid = ActionFailure(flow, nested, member);
            var mismatch = ActionFailure(flow, select);
            flow.Place(new CursorBlock(() =>
            {
                EmitFrameAllocation(3 + frame, frame);
                if (sender is not null)
                {
                    SaveOutgoingX(3, 0);
                }

                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(read, location);
                if (next is not null)
                {
                    owner.EmitTupleCheck(0, 2, mismatch.Label);
                    owner.EmitTuplePart(0, 0, stateReg);
                }

                record.Check(this, stateReg, mismatch.Label);
                if (sender is not null)
                {
                    EmitOwnedRecordHeap(3, member);
                }

                owner.EmitTuplePart(stateReg, column.Index, member);
                if (sender is not null)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, member + 1);
                    owner.LiteralOperand(marker);
                    owner.Operand(YRegisterTag, 0);
                }

                EmitDetailRecordTest(
                    member,
                    nested.Arity,
                    Term.A(nested.Name),
                    invalid.Label
                );
                EmitOwnedRecordHeap(nested.Arity + record.Width + 2 + (next is null ? 5 : 0), member + 1 + frame);
                EmitOwnedRecordUpdate(
                    nested.Arity,
                    XRegisterTag,
                    member,
                    member,
                    [(element.Index, XRegisterTag, member + 1, constant)],
                    operandType: TupleTypeBits,
                    forceCopy: sender is not null
                );
                EmitOwnedRecordUpdate(
                    record.Width,
                    XRegisterTag,
                    stateReg,
                    next is null ? 0 : 2,
                    [(field.Index, XRegisterTag, member, null)],
                    operandType: TupleTypeBits
                );
                if (next is null)
                {
                    owner.EmitTupleHeader(XRegisterTag, 4);
                    owner.LiteralOperand(head);
                    owner.LiteralOperand(target);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(extra!);
                    owner.EmitFrameReturn(frame);
                }
                else
                {
                    owner.EmitTuplePart(0, 1, 3);
                    owner.EmitConstant(target, 1);
                    owner.EmitConstant(head, 0);
                    EmitRetiredBranch(next, frame, at);
                }
            }));

            return true;
        }
    }
}
