using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ActionShape(
            Atom Tag,
            int Width,
            Erlang.Pattern.Variable? Alias,
            ActionField[] Members
        )
        {
            public void Check(
                GeneralEmitter emitter,
                int input,
                int failure,
                bool proven = false
            )
            {
                emitter.EmitDetailRecordTest(
                    input,
                    Width,
                    Tag,
                    failure,
                    proven ? TupleTypeBits : 0
                );
            }

            public bool Matches(Expr.RecordUpdate update, Erlang.Pattern.Variable? name = null) =>
                update.Value is Expr.Variable source && source.Name == (name ?? Alias)?.Name
                && update.Name == Tag.Name && update.Arity == Width
                && update.Fields.All(field => field.Index > 0 && field.Index < Width)
                && update.Fields.Select(field => field.Index).Distinct().Count() == update.Fields.Count;
        }

        private sealed record ActionField(int Index, Pattern Shape);

        private static ActionShape? ReadActionShape(Pattern shape)
        {
            Erlang.Pattern.Variable? binding = null;
            if (shape is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var captured, out shape) || IsWildcard(captured))
                {
                    return null;
                }

                binding = captured;
            }

            if (shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || tuple.Items.Count >= RecordUpdateArityLimit)
            {
                return null;
            }

            var fields = tuple.Items.Select((item, index) => new ActionField(index, item))
                .Skip(1).Where(field => !IsWildcard(field.Shape)).ToArray();

            return new(
                tag,
                tuple.Items.Count,
                binding,
                fields
            );
        }

        private static bool IsEventUpdate(Expr.RecordUpdate update, Erlang.Pattern.Variable baseValue) =>
            update.Value is Expr.Variable input && input.Name == baseValue.Name && update.Arity < RecordUpdateArityLimit
            && update.Fields.All(field => field.Index > 0 && field.Index < update.Arity)
            && update.Fields.Select(field => field.Index).Distinct().Count() == update.Fields.Count;

        private bool BindActionCall(ref Expr.Call call)
        {
            if (!TryResolveOrdinaryCallTarget(call, out var module))
            {
                return false;
            }

            call = call with
            {
                Module = module
            };

            return true;
        }

        private CursorBlock ActionFailure(
            CursorFlow flow,
            int source,
            int line,
            string? file,
            byte opcode = BadRecord
        )
        {
            var block = new CursorBlock(() =>
            {
                if (line > 0)
                {
                    owner.EmitLine(new(file ?? location.File, line));
                }

                owner.Op(opcode, XRegisterTag, source);
            })
            {
                Incoming = true
            };
            flow.Fail(block);

            return block;
        }

        private CursorBlock ActionFailure(CursorFlow flow, Expr.RecordUpdate update, int register) =>
            ActionFailure(
                flow,
                register,
                update.FailureSourceLine,
                update.FailureSourceFile
            );

        private CursorBlock ActionFailure(CursorFlow flow, Expr.Match match) =>
            ActionFailure(
                flow,
                0,
                match.SourceLine,
                match.PreprocessorFile,
                BadMatch
            );

        private CursorBlock ActionMapError(Expr.Map map, int source, int? frame) =>
            new(() => EmitIndexedBadMap(source, frame, new(map.FailureSourceFile ?? location.File, map.FailureSourceLine)))
            {
                Incoming = true
            };

        private void EmitActionColumns(
            Expr.RecordUpdate update,
            int tag,
            int source,
            int result,
            params (int Index, int Tag, int Input, int Type)[] columns
        ) =>
            EmitActionColumnsTo(
                update,
                tag,
                source,
                XRegisterTag,
                result,
                columns
            );

        private void EmitActionColumnsTo(
            Expr.RecordUpdate update,
            int tag,
            int source,
            int resultTag,
            int result,
            params (int Index, int Tag, int Input, int Type)[] columns
        )
        {
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, update.Arity);
            owner.EmitTypedRegister(source, TupleTypeBits, registerTag: tag);
            owner.Operand(resultTag, result);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, columns.Length * 2);
            foreach (var column in columns.OrderBy(field => field.Index))
            {
                owner.Operand(BeamWire.UnsignedTag, column.Index + 1);
                if (column.Type == 0)
                {
                    owner.Operand(column.Tag, column.Input);
                }
                else
                {
                    owner.EmitTypedRegister(column.Input, column.Type, registerTag: column.Tag);
                }
            }
        }

        private static (Term Key, Expr.Map Change)? ReadActionMap(Expr value, Erlang.Pattern.Variable basis, string payload) =>
            value is Expr.Map
            {
                Base: Expr.Variable input,
                Fields: [{ Key: var key, Value: Expr.Variable item, Exact: false }]
            } map && basis.Name == input.Name && payload == item.Name && TryFoldSourceConstant(key, out var literal)
            ? (literal, map) : null;

        private void EmitActionMap(
            Term key,
            int source,
            int value,
            int target,
            int live
        )
        {
            EmitMapInstruction(
                false,
                0,
                source,
                live,
                1,
                target
            );
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, value);
        }

        private bool TryEmitGroupedActionEvents(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 3
                || function.Clauses.Count < 4 || function.Clauses.Any(row => row.Guard is not null)
                || ReadPrefixedEventTail(function.Clauses[^1]) is not { } otherwise)
            {
                return false;
            }

            var tagged = new List<Clause>();
            var selectors = new SortedDictionary<Atom, List<Clause>>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns[0] is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    if (!selectors.TryGetValue(atom, out var rows))
                    {
                        selectors.Add(atom, rows = []);
                    }
                    rows.Add(row);
                }
                else if (row.Patterns[0] is Erlang.Pattern.Tuple)
                {
                    tagged.Add(row);
                }
                else
                {
                    return false;
                }
            }

            if (tagged.Count == 0 || selectors.Count < 2)
            {
                return false;
            }

            var flow = new CursorFlow();
            var miss = new CursorBlock(otherwise) { Incoming = true };
            var exits = new Dictionary<Term, CursorBlock>();
            var arms = selectors.Reverse().Select(pair =>
                (pair.Key, Rows: pair.Value.ToArray(), Entry: new CursorBlock { Incoming = true })).ToArray();
            var select = new CursorBlock(() => owner.EmitMembershipSelect(
                0, miss.Label, arms.Reverse().Select(arm => ((Term)arm.Key, arm.Entry.Label))))
            {
                Incoming = true
            };

            if (!PlanActionRequests(
                flow,
                tagged.ToArray(),
                select,
                miss
            ))
            {
                return false;
            }

            flow.Place(select);
            foreach (var arm in arms)
            {
                flow.Place(arm.Entry);
                if (arm.Rows.Length == 1 && ReadSimpleEventAction(arm.Rows[0]) is { } action)
                {
                    arm.Entry.Emit = action;
                }
                else if (!PlanActionPayloads(
                    flow,
                    arm.Rows,
                    arm.Entry,
                    miss,
                    exits
                ))
                {
                    return false;
                }
            }

            flow.Place(miss);

            return flow.Write(this);
        }

        private bool PlanActionRequests(
            CursorFlow flow,
            Clause[] requests,
            CursorBlock select,
            CursorBlock miss
        )
        {
            if (ReadActionShape(requests[0].Patterns[0]) is not { Width: 2, Alias: null } origin
                || requests.Any(row => ReadActionShape(row.Patterns[0]) is not
                { Width: 2, Alias: null, Members: [{ Shape: Erlang.Pattern.Variable }] } source || !source.Tag.Equals(origin.Tag)))
            {
                return false;
            }

            var pairs = requests.Where(row => row.Patterns[1] is Erlang.Pattern.Tuple).ToArray();
            var other = requests.Where(row => row.Patterns[1] is not Erlang.Pattern.Tuple).ToArray();
            if (pairs.Length == 0 || other.Length > 1)
            {
                return false;
            }

            var scalar = new CursorBlock { Incoming = true };
            bool shared = pairs.Length > 1;
            flow.Place(new CursorBlock(() =>
            {
                owner.Op(IsTuple, LabelTag, select.Label);
                owner.Operand(XRegisterTag, 0);
                origin.Check(
                    this,
                    0,
                    miss.Label,
                    proven: true
                );
                if (shared)
                {
                    owner.EmitTuplePart(0, 1, 3);
                }
                if (other.Length != 0)
                {
                    owner.Op(IsTuple, LabelTag, scalar.Label);
                    owner.Operand(XRegisterTag, 1);
                }
            }));

            if (shared)
            {
                if (other.Length != 1 || !PlanRequestAlternatives(flow, pairs, miss))
                {
                    return false;
                }
            }
            else if (!PlanActionReply(
                flow,
                pairs[0],
                miss,
                other.Length != 0,
                origin.Tag
            ))
            {
                return false;
            }

            if (other.Length != 0)
            {
                if (other[0].Patterns[1] is not Erlang.Pattern.Literal { Value: Atom key })
                {
                    return false;
                }

                scalar.Emit = () => owner.EmitAtomTest(1, key.Name, miss.Label);
                flow.Place(scalar);
                if (!(shared ? PlanActionReset(flow, other[0]) : PlanActionSend(flow, other[0], miss)))
                {
                    return false;
                }
            }

            return true;
        }

        private bool PlanActionReply(
            CursorFlow flow,
            Clause row,
            CursorBlock miss,
            bool checkedTuple,
            Atom origin
        )
        {
            if (row.Patterns[0] is not Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable sender] }
                || ReadActionShape(row.Patterns[1]) is not { Alias: null, Width: 2, Members: [{ Shape: Erlang.Pattern.Variable payload }] } key
                || ReadActionShape(row.Patterns[2]) is not { Alias: { } state, Members: [{ Shape: Erlang.Pattern.Variable basis } column] } record
                || !DistinctBindings(
                    sender,
                    payload,
                    state,
                    basis
                )
                || row.Body is not Expr.Tuple
                {
                    Items: [var outer, var mode, Expr.RecordUpdate { Fields: [var field] } update,
                        Expr.List
                    {
                        Tail: null, Items: [Expr.Tuple
                        {
                            Items: [var name, Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable from] }, var value]
                        }]
                    }]
                } || !record.Matches(update) || !origin.Equals(tag.Value) || from.Name != sender.Name
                || ReadActionMap(field.Value, basis, payload.Name) is not { } change
                || ReadCheckedEventConstant(outer) is not { } result || ReadCheckedEventConstant(mode) is not { } target
                || ReadCheckedEventConstant(name) is not { } action || ReadCheckedEventConstant(value) is not { } argument)
            {
                return false;
            }

            var badMap = ActionMapError(change.Change, 3, null);
            flow.Place(new CursorBlock(() =>
            {
                key.Check(
                    this,
                    1,
                    miss.Label,
                    checkedTuple
                );
                record.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, column.Index, 3);
                EmitMapTest(3, badMap.Label);
                owner.EmitTuplePart(1, 1, 1);
                EmitActionMap(
                    change.Key,
                    3,
                    1,
                    1,
                    4
                );
                EmitOwnedRecordHeap(record.Width + 1 + 4 + ConsHeapWords + 5, 3);
                EmitOwnedRecordUpdate(
                    record.Width,
                    XRegisterTag,
                    2,
                    1,
                    [(field.Index, XRegisterTag, 1, null)],
                    operandType: MapTypeBits
                );
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(action);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(argument);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(result);
                owner.LiteralOperand(target);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }));
            flow.Place(badMap);

            return true;
        }

        private bool PlanActionSend(CursorFlow flow, Clause row, CursorBlock miss)
        {
            if (row.Patterns[0] is not Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable sender] }
                || ReadActionShape(row.Patterns[2]) is not
                {
                    Alias: { } state,
                    Members: [var first, var second, { Shape: Erlang.Pattern.Variable previous } nested,
                    { Shape: Erlang.Pattern.Variable input } context]
                } record
                || ReadActionShape(first.Shape) is not
                {
                    Alias: null, Members: [{ Shape: Erlang.Pattern.Variable a } left, { Shape: Erlang.Pattern.Variable b } right]
                } source
                || ReadActionShape(second.Shape) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable mode } column] } options
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call { Arguments: [] } create },
                    Expr.Match { Pattern: Erlang.Pattern.Variable prepared, Value: Expr.Call prepare },
                    Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call { Arguments: [] } generate },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable payload, Erlang.Pattern.Variable replacement] },
                        Value: Expr.Call encode
                    } split,
                    Expr.Call send,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable final, Value: Expr.RecordUpdate
                        {
                            Fields: [
                            { Value: Expr.Variable stored } change,
                            {
                                Value: Expr.RecordUpdate
                                {
                                    Fields: [
                                    { Value: Expr.Variable generated } firstField,
                                    { Value: Expr.Tuple { Items: [var key, Expr.Variable peer] } } secondField
                            ]
                                } inner
                            } replace
                        ]
                        } update
                    },
                    Expr.Call { Arguments: [var head, var next, Expr.Variable returned] } tail
                ]
                } || !record.Matches(update) || !IsEventUpdate(inner, previous)
                || firstField.Index >= secondField.Index
                || !DistinctBindings(
                    sender,
                    state,
                    previous,
                    input,
                    a,
                    b,
                    mode,
                    value,
                    prepared,
                    token,
                    payload,
                    replacement,
                    final
                )
                || !MatchesVariables(prepare.Arguments, value, mode) || !MatchesVariables(
                    encode.Arguments,
                    prepared,
                    mode,
                    input
                )
                || !MatchesVariables(
                    send.Arguments,
                    a,
                    b,
                    payload
                )
                || stored.Name != replacement.Name || generated.Name != token.Name || peer.Name != sender.Name
                || returned.Name != final.Name || !TryFoldSourceConstant(key, out var marker)
                || ReadCheckedEventConstant(head) is not { } target || ReadCheckedEventConstant(next) is not { } other
                || !BindActionCall(ref create) || !BindActionCall(ref prepare) || !BindActionCall(ref generate)
                || !BindActionCall(ref encode) || !BindActionCall(ref send) || !BindActionCall(ref tail))
            {
                return false;
            }

            var invalid = ActionFailure(flow, inner, 0);
            var mismatch = ActionFailure(flow, split);
            flow.Place(new CursorBlock(() =>
            {
                record.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, first.Index, 3);
                source.Check(this, 3, miss.Label);
                owner.EmitTuplePart(2, second.Index, 4);
                options.Check(this, 4, miss.Label);
                EmitFrameAllocation(5, 5);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(3, 1);
                SaveOutgoingX(4, 2);
                SaveOutgoingX(2, 3);
                SaveOutgoingX(0, 4);
                var at = EmitBranchCall(create, location);
                EmitSavedTupleField(
                    YRegisterTag,
                    2,
                    column.Index,
                    2
                );
                ReloadOutgoingY(2, 1);
                at = EmitBranchCall(prepare, at);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(generate, at);
                owner.EmitTuplePart(
                    3,
                    context.Index,
                    2,
                    YRegisterTag
                );
                ReloadOutgoingY(0, 3);
                ReloadOutgoingY(2, 1);
                SaveOutgoingX(0, 2);
                owner.EmitSlotKills([0]);
                owner.MoveToX0(XRegisterTag, 3);
                at = EmitBranchCall(encode, at);
                owner.EmitTupleCheck(0, 2, mismatch.Label);
                owner.EmitTuplePart(0, 0, 2);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    0
                );
                owner.EmitTuplePart(
                    1,
                    left.Index,
                    0,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    1,
                    right.Index,
                    1,
                    YRegisterTag
                );
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 4);
                at = EmitBranchCall(send, at);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTuplePart(
                    2,
                    nested.Index,
                    0,
                    YRegisterTag
                );
                owner.EmitTuplePart(
                    3,
                    1,
                    1,
                    YRegisterTag
                );
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, 1);
                EmitDetailRecordTest(
                    0,
                    inner.Arity,
                    Term.A(inner.Name),
                    invalid.Label
                );
                EmitOwnedRecordHeap(inner.Arity + record.Width + 2, 2);
                EmitActionColumns(
                    inner,
                    XRegisterTag,
                    0,
                    0,
                    (firstField.Index, YRegisterTag, 1, 0),
                    (secondField.Index, XRegisterTag, 1, TupleTypeBits)
                );
                EmitActionColumns(
                    update,
                    YRegisterTag,
                    2,
                    2,
                    (change.Index, YRegisterTag, 0, 0),
                    (replace.Index, XRegisterTag, 0, TupleTypeBits)
                );
                owner.EmitConstant(other, 1);
                owner.EmitConstant(target, 0);
                EmitRetiredBranch(tail, 4, at);
            }));

            return true;
        }

        private bool PlanActionTransform(
            CursorFlow flow,
            CursorBlock entry,
            Clause row,
            CursorBlock miss
        )
        {
            if (ReadActionShape(row.Patterns[1]) is not { Alias: null, Width: 2, Members: [{ Shape: Erlang.Pattern.Variable payload }] } key
                || ReadActionShape(row.Patterns[2]) is not
                {
                    Alias: { } state, Members: [{ Shape: Erlang.Pattern.Variable prior } nested, { Shape: Erlang.Pattern.Variable basis } context]
                } record
                || row.Body is not Expr.Call
                {
                    Arguments: [Expr.RecordUpdate
                    {
                        Fields: [
                        { Value: Expr.RecordUpdate { Fields: [var field] } inner } replace, var write
                    ]
                    } update, var extra]
                } tail || !DistinctBindings(
                    payload,
                    state,
                    prior,
                    basis
                )
                || !record.Matches(update) || !IsEventUpdate(inner, prior) || !TryFoldSourceConstant(field.Value, out var value)
                || ReadActionMap(write.Value, basis, payload.Name) is not { } change
                || !TryFoldSourceConstant(extra, out var suffix) || !BindActionCall(ref tail))
            {
                return false;
            }

            var badRecord = ActionFailure(flow, inner, 0);
            var badMap = ActionMapError(change.Change, 3, null);
            entry.Emit = () =>
            {
                key.Check(this, 1, miss.Label);
                record.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, nested.Index, 0);
                EmitDetailRecordTest(
                    0,
                    inner.Arity,
                    Term.A(inner.Name),
                    badRecord.Label
                );
                EmitOwnedRecordHeap(inner.Arity + 1, 3);
                EmitOwnedRecordUpdate(
                    inner.Arity,
                    XRegisterTag,
                    0,
                    0,
                    [(field.Index, 0, 0, value)],
                    forceCopy: true
                );
                owner.EmitTuplePart(2, context.Index, 3);
                EmitMapTest(3, badMap.Label);
                owner.EmitTuplePart(1, 1, 1);
                EmitActionMap(
                    change.Key,
                    3,
                    1,
                    1,
                    4
                );
                EmitOwnedRecordHeap(record.Width + 1, 3);
                EmitActionColumns(
                    update,
                    XRegisterTag,
                    2,
                    0,
                    (replace.Index, XRegisterTag, 0, TupleTypeBits),
                    (write.Index, XRegisterTag, 1, MapTypeBits)
                );
                owner.EmitConstant(suffix, 1);
                if (tail.Module is null)
                {
                    owner.copiedProductTransfers.Add((Expr.Call)row.Body);
                }

                EmitPreparedTail(tail, location);
            };
            flow.Place(badMap);

            return true;
        }
    }
}
