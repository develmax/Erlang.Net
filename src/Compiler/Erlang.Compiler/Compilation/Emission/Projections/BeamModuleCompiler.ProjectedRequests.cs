using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OptionalProjection(Expr.RecordAccess Field, Term Key, Term Fallback);

        private OptionalProjection? ReadOptionalProjection(Expr expression, Erlang.Pattern.Variable origin)
        {
            if (owner.CoreMapCallsEnabled && expression is Expr.Call
                {
                    Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                    Arguments: [var lookup, Expr.RecordAccess { Value: Expr.Variable input } record, var replacement]
                } && input.Name == origin.Name && TryFoldSourceConstant(lookup, out var key)
                && TryFoldSourceConstant(replacement, out var fallback))
            {
                return new(record, key, fallback);
            }

            return null;
        }

        private CursorBlock PlaceRequestFailure(
            CursorFlow flow,
            int source,
            int line,
            string? file,
            int tag = XRegisterTag,
            byte opcode = BadRecord,
            bool emitLine = true
        )
        {
            var block = new CursorBlock(() =>
            {
                if (emitLine && line > 0)
                {
                    owner.EmitLine(new(file ?? location.File, line));
                }
                owner.Op(opcode, tag, source);
            })
            {
                Incoming = true
            };
            flow.Fail(block);

            return block;
        }

        private void PlanRequestDefault(
            CursorFlow flow,
            CursorBlock entry,
            OptionalProjection plan,
            CursorBlock badMap,
            Action before,
            Action after
        )
        {
            var missing = new CursorBlock(() => owner.EmitConstant(plan.Fallback, 0)) { Incoming = true };
            var join = new CursorBlock(after) { Incoming = true };
            entry.Emit = () =>
            {
                before();
                EmitMapTest(0, badMap.Label);
                owner.Op(GetMapElements, LabelTag, missing.Label);
                owner.EmitTypedRegister(0, MapTypeBits);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(plan.Key);
                owner.Operand(XRegisterTag, 0);
                owner.Op(Jump, LabelTag, join.Label);
            };
            flow.Place(missing);
            flow.Place(join);
        }

        private bool PlanProjectedRequest(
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
            ] || ReadActionShape(source) is not
            {
                Alias: { } initial, Members: [
                    var first, var second, { Shape: AliasPattern alias } map, var fourth,
                { Shape: Erlang.Pattern.Variable basis } protocol,
                { Shape: Erlang.Pattern.Variable session } savedSession,
                { Shape: Erlang.Pattern.Variable values } savedValues
                ]
            } state || ReadActionShape(first.Shape) is not
            {
                Alias: null, Members: [
                { Shape: Erlang.Pattern.Variable device } transport,
                { Shape: Erlang.Pattern.Variable arg1 } left,
                { Shape: Erlang.Pattern.Variable arg2 } right,
                { Shape: Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable socket] } } pair,
                { Shape: Erlang.Pattern.Variable cache } store,
                { Shape: Erlang.Pattern.Variable callback } accessor
                ]
            } context || !IsEffectWildcard(ignored)
            || ReadActionShape(second.Shape) is not
            { Alias: { } env, Members: [{ Shape: Erlang.Pattern.Variable input } field] } nested
            || !TryReadPatternAlias(alias, out var options, out var mapping)
            || mapping is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable versions }] }
            || ReadActionShape(fourth.Shape) is not
            { Alias: null, Members: [{ Shape: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, var unused] } } member] } info
            || !IsEffectWildcard(unused) || row.Body is not Expr.Sequence
            {
                Items: [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable lookup,
                    Value: Expr.Call { Arguments: [var index, Expr.Variable table] } get
                },
                Expr.Call
                {
                    Arguments: [Expr.Variable channel, Expr.Variable address,
                        Expr.List { Tail: null, Items: [Expr.Tuple { Items: [var option, Expr.Variable param] }] }]
                } configure,
                Expr.Match { Pattern: Erlang.Pattern.Variable data, Value: Expr.Call convert },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable selected,
                    Value: Expr.Call { Arguments: [Expr.Tuple packed, ..] } choose
                },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable request,
                    Value: Expr.Call { Arguments: [_, _, _, _, Expr.RecordAccess { Value: Expr.Variable prior } projection, Expr.Variable control] } build
                },
                Expr.Match { Pattern: Erlang.Pattern.Variable optional, Value: var read },
                Expr.Match { Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call refresh },
                Expr.Match { Pattern: Erlang.Pattern.Variable version, Value: Expr.RecordAccess { Value: Expr.Variable checkedSource } next },
                Expr.Match { Pattern: Erlang.Pattern.Variable calculated, Value: Expr.Call select },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable prepared,
                    Value: Expr.Call { Arguments: [Expr.RecordUpdate seed] } produce
                },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable current, Erlang.Pattern.Variable tail] },
                    Value: Expr.Call { Arguments: [Expr.Variable preparedRequest, Expr.RecordUpdate packet] } send
                } split,
                Expr.Match { Pattern: Erlang.Pattern.Variable finished, Value: Expr.RecordUpdate update },
                Expr.Call
                {
                    Arguments: [var mode, var token, Expr.Variable result, Expr.List
                    {
                        Items: [Expr.Tuple { Items: [var eventKey, Expr.Variable timeout, var close] }], Tail: Expr.Variable continuation
                    }]
                } dispatch
            ]
            }
            || !DistinctBindings(
                initial,
                sender,
                time,
                basis,
                session,
                values,
                device,
                arg1,
                arg2,
                socket,
                cache,
                callback,
                env,
                input,
                options,
                versions,
                flag,
                lookup,
                data,
                selected,
                request,
                optional,
                changed,
                version,
                calculated,
                prepared,
                current,
                tail,
                finished
            )
            || !ReadsMapGet(get) || table.Name != basis.Name || !TryFoldSourceConstant(index, out var probe)
            || channel.Name != device.Name || address.Name != socket.Name || param.Name != lookup.Name
            || !TryFoldSourceConstant(option, out var optionTag) || !BindActionCall(ref configure)
            || !MatchesVariables(convert.Arguments, input) || !BindActionCall(ref convert)
            || !MatchesVariables(
                packed.Items,
                arg1,
                arg2,
                options
            )
            || !MatchesVariables(
                choose.Arguments.Skip(1).ToArray(),
                cache,
                callback,
                session,
                data
            )
            || !BindActionCall(ref choose)
            || !MatchesVariables(
                build.Arguments.Take(4).ToArray(),
                arg1,
                arg2,
                values,
                options
            )
            || prior.Name != selected.Name || control.Name != flag.Name || !BindActionCall(ref build)
            || ReadOptionalProjection(read, request) is not { } optionalField
            || !MatchesVariables(refresh.Arguments, optional, values) || !BindActionCall(ref refresh)
            || checkedSource.Name != request.Name || next.Name != optionalField.Field.Name || next.Arity != optionalField.Field.Arity
            || !MatchesVariables(select.Arguments, version, versions) || !BindActionCall(ref select)
            || !state.Matches(seed) || !BindActionCall(ref produce)
            || preparedRequest.Name != request.Name || !state.Matches(packet, prepared) || !BindActionCall(ref send)
            || !state.Matches(update, current) || result.Name != finished.Name || timeout.Name != time.Name
            || continuation.Name != tail.Name || !BindActionCall(ref dispatch)
            || !TryFoldSourceConstant(mode, out var selector) || !TryFoldSourceConstant(token, out var marker)
            || !TryFoldSourceConstant(eventKey, out var action) || !TryFoldSourceConstant(close, out var final))
            {
                return false;
            }

            if (seed.Fields.Count != 2 || packet.Fields.Count != 1 || update.Fields.Count != 4
                || seed.Fields.FirstOrDefault(item => item.Value is Expr.Variable) is not { Value: Expr.Variable fresh } valueField
                || fresh.Name != changed.Name || !GetNested(
                    seed,
                    version,
                    out var a,
                    out int aField
                )
                || !GetNested(
                    packet,
                    calculated,
                    out var b,
                    out int bField
                )
                || !GetNested(
                    update,
                    version,
                    out var c,
                    out int cField
                )
                || update.Fields.FirstOrDefault(item => item.Value is Expr.Variable) is not { Value: Expr.Variable active } chosen
                || active.Name != selected.Name
                || update.Fields.FirstOrDefault(item => item.Value is Expr.RecordUpdate { Value: Expr.RecordAccess }) is not
                {
                    Value: Expr.RecordUpdate
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable projected } access,
                        Fields: [{ Value: Expr.Variable from } senderField]
                    } inner
                } target || inner.Arity >= RecordUpdateArityLimit || access.Arity != state.Width || access.Name != state.Tag.Name
                || projected.Name != current.Name || from.Name != sender.Name
                || update.Fields.FirstOrDefault(item => item.Value is Expr.Map) is not
                {
                    Value: Expr.Map
                    {
                        Base: Expr.Variable original, Fields: [{ Exact: true, Key: var updateKey, Value: var setting }]
                    } change
                } mapField || original.Name != basis.Name || !TryFoldSourceConstant(updateKey, out var mapKey)
                || !TryFoldSourceConstant(setting, out var mapValue))
            {
                return false;
            }

            var badInner = ActionFailure(flow, inner, 3);
            var badCurrent = PlaceRequestFailure(
                flow,
                2,
                access.SourceLine,
                access.PreprocessorFile,
                emitLine: access.SourceLine != inner.FailureSourceLine
            );
            var badPair = ActionFailure(flow, split);
            var badPacket = ActionFailure(flow, packet, 0);
            var badRequest = PlaceRequestFailure(
                flow,
                0,
                optionalField.Field.SourceLine,
                optionalField.Field.PreprocessorFile
            );
            var badProjection = PlaceRequestFailure(
                flow,
                0,
                projection.SourceLine,
                projection.PreprocessorFile
            );
            var badMap = new CursorBlock(() => EmitDefaultMapError(XRegisterTag, 0, 11)) { Incoming = true };
            PlanRequestDefault(
                flow,
                entry,
                optionalField,
                badMap,
                Before,
                After
            );
            flow.Place(badMap);

            return true;

            bool GetNested(
                Expr.RecordUpdate sourceUpdate,
                Erlang.Pattern.Variable value,
                out RecordUpdateField column,
                out int position
            )
            {
                column = sourceUpdate.Fields.FirstOrDefault(item => item.Value is Expr.RecordUpdate { Value: Expr.Variable })!;
                position = 0;
                if (column is not { Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable selectedField } edit] } record }
                    || !nested.Matches(record) || selectedField.Name != value.Name)
                {
                    return false;
                }
                position = edit.Index;

                return true;
            }

            void Before()
            {
                owner.EmitTuplePart(1, 0, 4);
                owner.EmitTuplePart(1, 1, 5);
                owner.EmitAtomTest(4, tag.Name, miss.Label);
                state.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, first.Index, 4);
                context.Check(this, 4, miss.Label);
                owner.EmitTuplePart(4, pair.Index, 6);
                EmitTupleArityGuard(6, 2, miss.Label);
                owner.EmitTuplePart(2, second.Index, 7);
                nested.Check(this, 7, miss.Label);
                owner.EmitTuplePart(2, map.Index, 8);
                EmitMapTest(8, miss.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    8,
                    miss.Label,
                    (key, XRegisterTag, 9)
                );
                owner.EmitTuplePart(2, fourth.Index, 10);
                info.Check(this, 10, miss.Label);
                owner.EmitTuplePart(10, member.Index, 10);
                EmitTupleArityGuard(10, 2, miss.Label);
                owner.EmitTuplePart(2, protocol.Index, 0);
                owner.EmitCallLine(get, location);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
                owner.LiteralOperand(probe);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitFrameAllocation(11, 11, 3 + ConsHeapWords);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(10, 2);
                SaveOutgoingX(9, 3);
                SaveOutgoingX(4, 4);
                SaveOutgoingX(7, 5);
                SaveOutgoingX(8, 6);
                SaveOutgoingX(0, 7);
                SaveOutgoingX(5, 8);
                SaveOutgoingX(3, 9);
                SaveOutgoingX(2, 10);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(optionTag);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
                owner.EmitTuplePart(6, 1, 1);
                owner.EmitTuplePart(4, transport.Index, 0);
                var at = EmitBranchCall(configure, CallLocation(get, location));
                EmitSavedRecordField(5, field.Index, 0);
                at = EmitBranchCall(convert, at);

                // The two leading key fields remain live across the lookup.
                // Project them once just before the tuple construction.
                EmitOwnedRecordHeap(4, 1);
                SaveEventField(4, left.Index, 1);
                SaveEventField(4, right.Index, 0);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, 6);
                EmitSavedRecordField(4, store.Index, 2);
                EmitSavedRecordField(4, accessor.Index, 3);
                EmitSavedRecordField(10, savedSession.Index, 4);
                for (int i = 2; i < choose.Arguments.Count; i++)
                {
                    owner.Op(Swap, XRegisterTag, i);
                    owner.Operand(XRegisterTag, i - 1);
                }
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, choose.Arguments.Count - 1);
                owner.EmitSlotKills([4]);
                at = EmitBranchCall(choose, at);
                SaveOutgoingX(0, 4);
                owner.EmitRecordTest(
                    badProjection.Label,
                    XRegisterTag,
                    0,
                    Term.A(projection.Name),
                    projection.Arity
                );
                owner.EmitTuplePart(0, projection.Index, 4);
                EmitSavedRecordField(2, 0, 5);
                SaveEventField(10, savedValues.Index, 2);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(6, 3);
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([0, 1, 6]);
                EmitBranchCall(build, at);
                SaveOutgoingX(0, 6);
                var header = optionalField.Field;
                owner.EmitRecordTest(
                    badRequest.Label,
                    XRegisterTag,
                    0,
                    Term.A(header.Name),
                    header.Arity
                );
                owner.EmitTuplePart(0, header.Index, 0);
            }

            void After()
            {
                ReloadOutgoingY(2, 1);
                owner.EmitSlotKills([2]);
                EmitRangeTrim(2, 9);
                var at = EmitBranchCall(refresh, CallLocation(build, location));
                SaveEventField(4, next.Index, 0);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 2);
                at = EmitBranchCall(select, at);

                EmitOwnedRecordHeap(nested.Width + state.Width + 2, 1);
                EmitOwnedRecordUpdate(
                    nested.Width,
                    YRegisterTag,
                    3,
                    1,
                    [(aField, YRegisterTag, 0, null)]
                );
                EmitActionColumns(
                    seed,
                    YRegisterTag,
                    8,
                    1,
                    (a.Index, XRegisterTag, 1, TupleTypeBits),
                    (valueField.Index, YRegisterTag, 1, 0)
                );
                SaveOutgoingX(0, 8);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 8);
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(produce, at);

                EmitOwnedRecordHeap(nested.Width + 1, 1);
                EmitOwnedRecordUpdate(
                    nested.Width,
                    YRegisterTag,
                    2,
                    1,
                    [(bField, YRegisterTag, 7, null)]
                );
                state.Check(this, 0, badPacket.Label);
                EmitOwnedRecordHeap(state.Width + 1, 2);
                EmitOwnedRecordUpdate(
                    state.Width,
                    XRegisterTag,
                    0,
                    1,
                    [(b.Index, XRegisterTag, 1, null)],
                    operandType: TupleTypeBits
                );
                ReloadOutgoingY(3, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    7
                );
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(2, 6);
                at = EmitBranchCall(send, at);
                EmitTupleArityGuard(0, 2, badPair.Label);
                EmitOwnedRecordHeap(nested.Width + 1, 1);
                EmitOwnedRecordUpdate(
                    nested.Width,
                    YRegisterTag,
                    0,
                    1,
                    [(cField, YRegisterTag, 5, null)]
                );
                owner.EmitTuplePart(0, 0, 2);
                state.Check(this, 2, badCurrent.Label);
                owner.EmitTuplePart(2, access.Index, 3);
                owner.EmitRecordTest(
                    badInner.Label,
                    XRegisterTag,
                    3,
                    Term.A(inner.Name),
                    inner.Arity
                );
                EmitOwnedRecordHeap(inner.Arity + 1, 4);
                EmitOwnedRecordUpdate(
                    inner.Arity,
                    XRegisterTag,
                    3,
                    3,
                    [(senderField.Index, YRegisterTag, 4, null)]
                );

                owner.EmitLine(new BeamSourceLocation(change.FailureSourceFile ?? location.File, change.FailureSourceLine));
                EmitMapInstruction(
                    true,
                    0,
                    2,
                    4,
                    1,
                    4,
                    sourceTag: YRegisterTag
                );
                owner.LiteralOperand(mapKey);
                owner.LiteralOperand(mapValue);
                EmitOwnedRecordHeap(state.Width + 1 + 4 + ConsHeapWords, 5);
                EmitActionColumns(
                    update,
                    XRegisterTag,
                    2,
                    1,
                    (c.Index, XRegisterTag, 1, TupleTypeBits),
                    (chosen.Index, YRegisterTag, 1, TupleTypeBits),
                    (mapField.Index, XRegisterTag, 4, MapTypeBits),
                    (target.Index, XRegisterTag, 3, TupleTypeBits)
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 3, 2);
                owner.LiteralOperand(action);
                owner.Operand(YRegisterTag, 3);
                owner.LiteralOperand(final);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(marker, 1);
                owner.EmitConstant(selector, 0);
                EmitPreparedFrameTail(new EntryCall(
                    dispatch,
                    dispatch.Module,
                    [],
                    []
                ), at, 6);
            }
        }
    }
}
