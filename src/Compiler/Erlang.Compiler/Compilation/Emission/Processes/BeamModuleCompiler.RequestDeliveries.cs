using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RequestDelivery(
            Term Selector,
            Term Marker,
            Expr.RecordUpdate Update,
            Expr.RecordUpdate Inner,
            int Field,
            int Destination,
            Term Key,
            Term Final,
            Term[] Prefix
        );

        private static RequestDelivery? ReadRequestDelivery(
            IReadOnlyList<Expr> arguments,
            ActionShape shape,
            Erlang.Pattern.Variable nested,
            Erlang.Pattern.Variable sender,
            Erlang.Pattern.Variable timeout
        )
        {
            if (arguments is not [var selector, var marker, Expr.RecordUpdate update, Expr.List
                {
                    Tail: null, Items: [.., Expr.Tuple
                    {
                        Items: [var key, Expr.Variable duration, var final]
                    }]
                } items]
                || duration.Name != timeout.Name || !shape.Matches(update)
                || update.Fields.FirstOrDefault(field => field.Value is Expr.RecordUpdate) is not
                {
                    Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable input } field] } inner
                } destination || !IsEventUpdate(inner, nested) || input.Name != sender.Name
                || !TryFoldSourceConstant(selector, out var state)
                || !TryFoldSourceConstant(marker, out var signal)
                || !TryFoldSourceConstant(key, out var action)
                || !TryFoldSourceConstant(final, out var value))
            {
                return null;
            }
            var prefix = new List<Term>();
            foreach (var item in items.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(item, out var literal))
                {
                    return null;
                }
                prefix.Add(literal);
            }

            return new(
                state,
                signal,
                update,
                inner,
                field.Index,
                destination.Index,
                action,
                value,
                prefix.ToArray()
            );
        }

        private void EmitDeliveryList(RequestDelivery delivery, int tag, int register)
        {
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(delivery.Key);
            owner.Operand(tag, register);
            owner.LiteralOperand(delivery.Final);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, delivery.Prefix.Length == 0 ? 3 : 1);
            for (int i = delivery.Prefix.Length - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(delivery.Prefix[i]), 1, i == 0 ? 3 : 1);
            }
        }

        private static int DeliveryHeap(RequestDelivery delivery) =>
            delivery.Update.Arity + 1 + delivery.Inner.Arity + 1 + 4 + ConsHeapWords * (delivery.Prefix.Length + 1);

        private bool PlanShortRequest(
            CursorFlow flow,
            Clause row,
            CursorBlock entry,
            CursorBlock miss
        )
        {
            if (row.Patterns is not [
                Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable sender] },
                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable time] },
                var source
            ] || ReadActionShape(source) is not { Alias: { } state } shape)
            {
                return false;
            }

            if (row.Body is Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items: [var choice] }], Body: Expr.Call yes },
                    { Guard: null, Patterns: [var fallback], Body: Expr.Call no }
                    ]
                } && IsEffectWildcard(fallback) && ReadClosedTuplePatternLiteral(choice) is { } test
                && shape.Members is [
                    var context,
                { Shape: MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable options }] } } map,
                { Shape: Erlang.Pattern.Variable nested } column
                ] && ReadActionShape(context.Shape) is
                { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable target } external] } inner
                && selector.Name == options.Name && DistinctBindings(
                    sender,
                    time,
                    state,
                    target,
                    options,
                    nested
                ))
            {
                var next = new CursorBlock { Incoming = true };
                var accepted = ReadInvocation(yes);
                var declined = ReadInvocation(no);
                if (accepted is null || declined is null)
                {
                    return false;
                }

                entry.Emit = () =>
                {
                    owner.EmitTuplePart(1, 0, 4);
                    owner.EmitAtomTest(4, tag.Name, miss.Label);
                    shape.Check(this, 2, miss.Label);
                    owner.EmitTuplePart(2, context.Index, 4);
                    inner.Check(this, 4, miss.Label);
                    owner.EmitTuplePart(2, map.Index, 5);
                    EmitMapTest(5, miss.Label);
                    EmitKnownMapFields(
                        XRegisterTag,
                        5,
                        miss.Label,
                        (key, XRegisterTag, 5)
                    );
                    owner.EmitTuplePart(4, external.Index, 0);
                    owner.EmitTuplePart(2, column.Index, 4);
                    owner.EmitTuplePart(1, 1, 1);
                    owner.Op(ExactEqualTest, LabelTag, next.Label);
                    owner.Operand(XRegisterTag, 5);
                    owner.LiteralOperand(Term.List(test));
                    accepted();
                };
                next.Emit = declined;
                flow.Place(next);

                return true;

                Action? ReadInvocation(Expr.Call call)
                {
                    if (call is not
                        {
                            DynamicRemote: true,
                            Arguments: [Expr.Variable module, Expr.Literal { Value: Atom name }, Expr.List { Tail: null } arguments]
                        } || module.Name != target.Name
                        || ReadRequestDelivery(
                            arguments.Items,
                            shape,
                            nested,
                            sender,
                            time
                        ) is not { Update.Fields.Count: 1 } dynamicDelivery)
                    {
                        return null;
                    }
                    var failure = ActionFailure(flow, dynamicDelivery.Inner, 4);

                    return () =>
                    {
                        owner.EmitRecordTest(
                            failure.Label,
                            XRegisterTag,
                            4,
                            Term.A(dynamicDelivery.Inner.Name),
                            dynamicDelivery.Inner.Arity
                        );
                        EmitFrameAllocation(5, 0, DeliveryHeap(dynamicDelivery));
                        EmitOwnedRecordUpdate(
                            dynamicDelivery.Inner.Arity,
                            XRegisterTag,
                            4,
                            3,
                            [(dynamicDelivery.Field, XRegisterTag, 3, null)]
                        );
                        EmitOwnedRecordUpdate(
                            shape.Width,
                            XRegisterTag,
                            2,
                            2,
                            [(dynamicDelivery.Destination, XRegisterTag, 3, null)],
                            operandType: TupleTypeBits
                        );
                        EmitDeliveryList(dynamicDelivery, XRegisterTag, 1);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            4
                        );
                        owner.EmitConstant(dynamicDelivery.Marker, 1);
                        owner.EmitConstant(name, 5);
                        owner.EmitConstant(dynamicDelivery.Selector, 0);
                        owner.EmitCallLine(call, location);
                        owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 4);
                        owner.Operand(BeamWire.UnsignedTag, 0);
                    };
                }
            }

            if (row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result,
                        Value: Expr.Map
                        {
                            Base: Expr.Variable basis, Fields: [
                            { Exact: false, Key: Expr.Literal { Value: Atom a }, Value: Expr.Call { Arguments: [] } first },
                            { Exact: false, Key: Expr.Literal { Value: Atom b }, Value: Expr.Call { Arguments: [] } second }
                                ]
                        } change
                    },
                        Expr.Call
                    {
                        Arguments: [Expr.Call { Arguments: [] } produce, Expr.Call self, var value]
                    } effect,
                        Expr.Call send
                    ]
                } || shape.Members is not [
                { Shape: Erlang.Pattern.Variable previous } firstField, { Shape: Erlang.Pattern.Variable original } secondField
                ] || basis.Name != previous.Name || a.Equals(b)
                || !DistinctBindings(
                    sender,
                    time,
                    state,
                    previous,
                    original,
                    result
                )
                || !BindActionCall(ref first) || !BindActionCall(ref second) || !BindActionCall(ref produce)
                || !BindActionCall(ref send) || !IsReceiverSelf(self) || !TryFoldSourceConstant(value, out var payload)
                || ReadRequestDelivery(
                    send.Arguments,
                    shape,
                    original,
                    sender,
                    time
                ) is not { Update.Fields.Count: 2 } delivery
                || delivery.Update.Fields.FirstOrDefault(field => field.Value is Expr.Variable) is not { Value: Expr.Variable changed } targetField
                || changed.Name != result.Name)
            {
                return false;
            }
            if (!BindActionCall(ref effect))
            {
                if (effect.DynamicRemote || effect.Function != SendAfterOperation || !owner.ResolvesErlangBif(effect))
                {
                    return false;
                }
                effect = effect with
                {
                    Module = ErlangModuleNames.Module
                };
            }

            var badMap = ActionMapError(change, 1, 4);
            var badRecord = ActionFailure(flow, delivery.Inner, 0);
            flow.Place(badMap);
            entry.Emit = () =>
            {
                owner.EmitTuplePart(1, 0, 4);
                owner.EmitTuplePart(1, 1, 5);
                owner.EmitAtomTest(4, tag.Name, miss.Label);
                shape.Check(this, 2, miss.Label);
                EmitFrameAllocation(6, 4);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(5, 1);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(2, 3);
                var at = EmitBranchCall(first, location);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(second, at);
                EmitSavedRecordField(3, firstField.Index, 1);
                EmitMapTest(1, badMap.Label);
                owner.Op(PutMapAssoc, LabelTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                foreach (var field in new[] { a, b }.OrderBy(key => key, AtomDispatchOrder))
                {
                    owner.LiteralOperand(field);
                    owner.Operand(field.Equals(a) ? YRegisterTag : XRegisterTag, 0);
                }
                at = EmitBranchCall(produce, at);
                EmitReceiverSelf(1);
                owner.EmitConstant(payload, 2);
                at = EmitBranchCall(effect, at);
                EmitSavedRecordField(3, secondField.Index, 0);
                owner.EmitRecordTest(
                    badRecord.Label,
                    XRegisterTag,
                    0,
                    Term.A(delivery.Inner.Name),
                    delivery.Inner.Arity
                );
                EmitOwnedRecordHeap(DeliveryHeap(delivery), 1);
                EmitOwnedRecordUpdate(
                    delivery.Inner.Arity,
                    XRegisterTag,
                    0,
                    0,
                    [(delivery.Field, YRegisterTag, 2, null)]
                );
                EmitActionColumns(
                    delivery.Update,
                    YRegisterTag,
                    3,
                    0,
                    (targetField.Index, YRegisterTag, 0, MapTypeBits),
                    (delivery.Destination, XRegisterTag, 0, TupleTypeBits)
                );
                EmitDeliveryList(delivery, YRegisterTag, 1);
                owner.EmitConstant(delivery.Marker, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(delivery.Selector, 0);
                EmitPreparedFrameTail(new EntryCall(
                    send,
                    send.Module,
                    [],
                    []
                ), at, 4);
            };

            return true;
        }
    }
}
