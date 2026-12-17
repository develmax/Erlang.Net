using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RequestInputs(
            Erlang.Pattern.Variable Source,
            Erlang.Pattern.Variable List,
            Erlang.Pattern.Variable First,
            Erlang.Pattern.Variable Option,
            Erlang.Pattern.Variable Value,
            Atom ListKey,
            Atom OptionKey,
            Atom ValueKey
        );

        private static RequestInputs? ReadRequestInputs(Pattern pattern)
        {
            if (pattern is not AliasPattern outer || !TryReadPatternAlias(outer, out var source, out var map)
                || map is not MapPattern { Fields.Count: 3 } fields)
            {
                return null;
            }

            var ordered = new SortedDictionary<Atom, Pattern>(AtomDispatchOrder);
            foreach (var item in fields.Fields)
            {
                if (item.Key is not Expr.Literal { Value: Atom key } || !ordered.TryAdd(key, item.Value))
                {
                    return null;
                }
            }
            if (ordered.Values.ToArray() is not [Erlang.Pattern.Variable value, Erlang.Pattern.Variable option, AliasPattern alias]
                || !TryReadPatternAlias(alias, out var list, out var pair)
                || pair is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } tail } || !IsEffectWildcard(tail))
            {
                return null;
            }
            var keys = ordered.Keys.ToArray();

            return new(
                source,
                list,
                head,
                option,
                value,
                keys[2],
                keys[1],
                keys[0]
            );
        }

        private static bool ReadRequestInvocation(
            Expr.Call apply,
            Erlang.Pattern.Variable receiver,
            out Atom name,
            out IReadOnlyList<Expr> arguments
        )
        {
            if (apply is
                {
                    DynamicRemote: true,
                    Arguments: [
                        Expr.Variable input, Expr.Literal { Value: Atom operation },
                        Expr.List { Tail: null } list
                    ]
                } && receiver.Name == input.Name)
            {
                name = operation;
                arguments = list.Items;

                return true;
            }
            name = null!;
            arguments = [];

            return false;
        }

        private bool PlanProtectedRequest(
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
                    var first, { Shape: Erlang.Pattern.Variable env } contextValue, var map, var fourth,
                { Shape: Erlang.Pattern.Variable session } savedSession,
                { Shape: Erlang.Pattern.Variable original } originalField,
                { Shape: Erlang.Pattern.Variable values } savedValues
                ]
            } state || ReadActionShape(first.Shape) is not
            {
                Alias: null, Members: [
                { Shape: Erlang.Pattern.Variable destination } receiver,
                { Shape: Erlang.Pattern.Variable arg1 } left,
                { Shape: Erlang.Pattern.Variable arg2 } right,
                { Shape: Erlang.Pattern.Variable arg3 } more,
                { Shape: Erlang.Pattern.Variable arg4 } last
                ]
            } context || ReadRequestInputs(map.Shape) is not { } options
            || ReadActionShape(fourth.Shape) is not
            {
                Alias: null, Members: [
                { Shape: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable flag, var unused] } } member,
                { Shape: Erlang.Pattern.Variable basis } prior
                ]
            } info || !IsEffectWildcard(unused)
            || row.Body is not Expr.Sequence
            {
                Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable seed, Value: Expr.Call create },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable lookup, Erlang.Pattern.Variable next] },
                    Value: Expr.Call load
                } split,
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable data,
                    Value: Expr.Call { Arguments: [Expr.Call self, ..] } choose
                },
                Expr.Match { Pattern: Erlang.Pattern.Variable extra, Value: Expr.Call produce },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable request,
                    Value: Expr.Call
                    {
                        Arguments: [_, _, _, _, Expr.RecordAccess { Value: Expr.Variable current } projection, ..]
                    } build
                },
                Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.Call refine },
                Expr.Match { Pattern: Erlang.Pattern.Variable complete, Value: Expr.Call augment },
                Expr.Match { Pattern: Erlang.Pattern.Variable optional, Value: var read },
                Expr.Match { Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call refresh },
                Expr.Match { Pattern: Erlang.Pattern.Variable prepared, Value: Expr.RecordUpdate stateUpdate },
                Expr.Match { Pattern: Erlang.Pattern.Variable deferred, Value: Expr.Call queue },
                Expr.Match { Pattern: Erlang.Pattern.Variable newValue, Value: Expr.Call derive },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable reference, Erlang.Pattern.Variable lambda] },
                    Value: Expr.Call { Arguments.Count: 0 } define
                } capture,
                Expr.Try attempt
            ]
            })
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                sender,
                time,
                initial,
                env,
                session,
                original,
                values,
                destination,
                arg1,
                arg2,
                arg3,
                arg4,
                options.Source,
                options.List,
                options.First,
                options.Option,
                options.Value,
                flag,
                basis,
                seed,
                lookup,
                next,
                data,
                extra,
                request,
                updated,
                complete,
                optional,
                changed,
                prepared,
                deferred,
                newValue,
                reference,
                lambda
            )
                || !MatchesVariables(create.Arguments, options.Source) || !BindActionCall(ref create)
                || !MatchesVariables(load.Arguments, initial) || !BindActionCall(ref load)
                || !IsReceiverSelf(self) || !MatchesVariables(choose.Arguments.Skip(1).ToArray(), options.Option, lookup)
                || !BindActionCall(ref choose) || !MatchesVariables(produce.Arguments, options.Source) || !BindActionCall(ref produce)
                || !MatchesVariables(
                    build.Arguments.Take(4).ToArray(),
                    arg1,
                    arg2,
                    values,
                    options.Source
                )
                || current.Name != session.Name || !MatchesVariables(
                    build.Arguments.Skip(5).ToArray(),
                    flag,
                    seed,
                    data,
                    extra,
                    arg3,
                    arg4
                )
                || !BindActionCall(ref build) || !MatchesVariables(
                    refine.Arguments,
                    request,
                    options.Value,
                    options.First
                )
                || !BindActionCall(ref refine) || !MatchesVariables(
                    augment.Arguments,
                    updated,
                    data,
                    options.First
                )
                || !BindActionCall(ref augment) || ReadOptionalProjection(read, updated) is not { } optionalField
                || !MatchesVariables(refresh.Arguments, optional, values) || !BindActionCall(ref refresh)
                || !state.Matches(stateUpdate, next) || stateUpdate.Fields.Count != 2
                || stateUpdate.Fields.FirstOrDefault(item => item.Value is Expr.Variable) is not { Value: Expr.Variable fresh } valueField
                || fresh.Name != changed.Name
                || stateUpdate.Fields.FirstOrDefault(item => item.Value is Expr.RecordUpdate) is not
                { Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable replacement } edit] } nested } environment
                || !IsEventUpdate(nested, env) || replacement.Name != options.First.Name
                || !ReadRequestInvocation(
                    queue,
                    destination,
                    out var queueName,
                    out var enqueue
                )
                || !MatchesVariables(enqueue, complete, prepared) || !MatchesVariables(derive.Arguments, options.List)
                || !BindActionCall(ref derive) || !BindActionCall(ref define))
            {
                return false;
            }

            if (attempt is not
                {
                    Clauses.Count: 0, After: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable accepted,
                            Value: Expr.Apply { Function: Expr.Variable invoke, Arguments: [Expr.Call submit] }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [var returned, var dropped] }, Value: Expr.Call send
                        } paired,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable exists,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: ErlangModuleNames.IsMapKey,
                                Arguments: [var key, Expr.Variable inspected]
                            } test
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.RecordUpdate update },
                        Expr.Match { Pattern: Erlang.Pattern.Variable selected, Value: Expr.Call pick },
                        Expr.Call dispatch
                    ]
                    },
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom kind },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable token, var exception] },
                            var trace
                        ]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable restored, Value: Expr.RecordUpdate recovery },
                            Expr.Call { Arguments: [Expr.Variable error, var outcome, Expr.Variable old] } handle
                        ]
                            }
                        }]
                } || !IsEffectWildcard(dropped) || !IsEffectWildcard(trace)
                || ReadActionShape(returned) is not { Alias: { } actual, Members: [{ Shape: Erlang.Pattern.Variable sub } from] } delivered
                || !state.Tag.Equals(delivered.Tag) || state.Width != delivered.Width
                || ReadActionShape(exception) is not { Alias: { } caught, Members.Length: 0 } failure
                || !BindOnce(new HashSet<string>(names, StringComparer.Ordinal), caught, restored)
                || !BindOnce(
                    names,
                    accepted,
                    actual,
                    sub,
                    exists,
                    result,
                    selected
                )
                || invoke.Name != lambda.Name || !MatchesVariables(submit.Arguments, deferred) || !BindActionCall(ref submit)
                || !ReadRequestInvocation(
                    send,
                    destination,
                    out var sendName,
                    out var transfer
                ) || !MatchesVariables(transfer, accepted)
                || !owner.ResolvesErlangBif(test) || inspected.Name != options.Source.Name || !TryFoldSourceConstant(key, out var probe)
                || !MatchesVariables(pick.Arguments, options.List) || !BindActionCall(ref pick)
                || !ReadRequestInvocation(
                    dispatch,
                    destination,
                    out var method,
                    out var arguments
                )
                || arguments is not [Expr.Variable selector, var marker, Expr.Variable final, Expr.List
                {
                    Tail: null, Items: [Expr.Tuple { Items: [var eventKey, Expr.Variable timeout, var close] }]
                }] || selector.Name != selected.Name || final.Name != result.Name || time.Name != timeout.Name
                || !TryFoldSourceConstant(marker, out var signal) || !TryFoldSourceConstant(eventKey, out var action)
                || !TryFoldSourceConstant(close, out var value) || token.Name != reference.Name || caught.Name != error.Name
                || old.Name != restored.Name || !TryFoldSourceConstant(outcome, out var reason) || !BindActionCall(ref handle))
            {
                return false;
            }

            if (!state.Matches(update, actual) || update.Fields.Count != 4
                || update.Fields.FirstOrDefault(item => item.Value is Expr.Variable) is not { Value: Expr.Variable kept } saved
                || kept.Name != session.Name
                || update.Fields.FirstOrDefault(item => item.Value is Expr.RecordUpdate
                { Value: Expr.Variable input } && input.Name == env.Name) is not
                { Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable revised } field] } modified } stored
                || modified.Arity != nested.Arity || modified.Name != nested.Name || revised.Name != newValue.Name
                || update.Fields.FirstOrDefault(item => item.Value is Expr.RecordUpdate
                { Value: Expr.Variable input } && input.Name == sub.Name) is not
                { Value: Expr.RecordUpdate { Fields.Count: 2 } extension } embedded
                || extension.Arity >= RecordUpdateArityLimit || !IsEventUpdate(extension, sub)
                || extension.Fields.FirstOrDefault(item => item.Value is Expr.Variable) is not { Value: Expr.Variable projected } direct
                || projected.Name != seed.Name
                || extension.Fields.FirstOrDefault(item => item.Value is Expr.Map) is not
                {
                    Value: Expr.Map
                    {
                        Base: Expr.Variable before, Fields: [
                        { Exact: false, Key: Expr.Literal { Value: Atom a }, Value: Expr.Variable storedValue },
                        { Exact: false, Key: Expr.Literal { Value: Atom b }, Value: Expr.Variable known }
                        ]
                    } change
                } table || before.Name != basis.Name || a.Equals(b) || storedValue.Name != extra.Name || known.Name != exists.Name
                || update.Fields.FirstOrDefault(item => item.Value is Expr.RecordUpdate { Value: Expr.RecordAccess }) is not
                {
                    Value: Expr.RecordUpdate
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable inputRecord } access,
                        Fields: [{ Value: Expr.Variable ownerField } targetField]
                    } inner
                } target || inner.Arity >= RecordUpdateArityLimit || access.Arity != state.Width || access.Name != state.Tag.Name
                || inputRecord.Name != actual.Name || ownerField.Name != sender.Name
                || !state.Matches(recovery) || recovery.Fields is not [
                {
                    Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable retained } restoredField] } backup
                } rollback] || !IsEventUpdate(backup, original) || retained.Name != sender.Name)
            {
                return false;
            }

            var badInner = ActionFailure(flow, inner, 3);
            var badExtension = ActionFailure(flow, extension, 3);
            var badResult = ActionFailure(flow, paired);
            var badRecovery = ActionFailure(flow, backup, 1);
            var badCapture = ActionFailure(flow, capture);
            var badState = PlaceRequestFailure(
                flow,
                2,
                stateUpdate.FailureSourceLine,
                stateUpdate.FailureSourceFile,
                YRegisterTag
            );
            var badEnv = PlaceRequestFailure(
                flow,
                8,
                nested.FailureSourceLine,
                nested.FailureSourceFile,
                YRegisterTag,
                emitLine: nested.FailureSourceLine != stateUpdate.FailureSourceLine
            );
            var badRequest = PlaceRequestFailure(
                flow,
                8,
                optionalField.Field.SourceLine,
                optionalField.Field.PreprocessorFile,
                YRegisterTag
            );
            var badProjection = PlaceRequestFailure(
                flow,
                1,
                projection.SourceLine,
                projection.PreprocessorFile,
                YRegisterTag
            );
            var badPair = ActionFailure(flow, split);
            var badChange = new CursorBlock { Incoming = true };
            var handler = new CursorBlock { Incoming = true };
            var propagate = new CursorBlock { Incoming = true };
            var badMap = new CursorBlock(() => EmitDefaultMapError(XRegisterTag, 0, 16)) { Incoming = true };
            PlanRequestDefault(
                flow,
                entry,
                optionalField,
                badMap,
                Before,
                After
            );
            badChange.Emit = () =>
            {
                EmitBadMapTuple(5, YRegisterTag);
                owner.EmitLine(new(change.FailureSourceFile ?? location.File, change.FailureSourceLine));
                owner.Op(ExternalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            };
            flow.Place(badChange);
            handler.Emit = Handler;
            flow.Place(handler);
            propagate.Emit = () =>
            {
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            };
            flow.Place(propagate);
            flow.Place(badMap);

            return true;


            void Before()
            {
                owner.EmitTuplePart(1, 0, 4);
                owner.EmitTuplePart(1, 1, 5);
                owner.EmitAtomTest(4, tag.Name, miss.Label);
                state.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, first.Index, 4);
                context.Check(this, 4, miss.Label);
                owner.frameEntryTupleReads.Add((entry.Label, 4, receiver.Index, 6));
                owner.EmitTuplePart(4, receiver.Index, 6);
                owner.EmitTuplePart(2, map.Index, 7);
                EmitMapTest(7, miss.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    7,
                    miss.Label,
                    (options.ListKey, XRegisterTag, 10),
                    (options.OptionKey, XRegisterTag, 9),
                    (options.ValueKey, XRegisterTag, 8)
                );
                owner.EmitNonemptyList(10, miss.Label);
                owner.EmitTuplePart(2, fourth.Index, 11);
                owner.Op(GetHead, XRegisterTag, 10);
                owner.Operand(XRegisterTag, 12);
                info.Check(this, 11, miss.Label);
                owner.EmitTuplePart(11, member.Index, 13);
                owner.frameEntryTupleReads.Add((entry.Label, 11, prior.Index, 11));
                owner.EmitTuplePart(11, prior.Index, 11);
                EmitTupleArityGuard(13, 2, miss.Label);
                EmitFrameAllocation(14, 16);
                EmitFrameInitialization(0, 4);
                SaveOutgoingX(13, 4);
                SaveOutgoingX(11, 5);
                SaveOutgoingX(12, 6);
                SaveOutgoingX(8, 7);
                SaveOutgoingX(9, 8);
                SaveOutgoingX(10, 9);
                SaveOutgoingX(6, 10);
                SaveOutgoingX(7, 11);
                SaveOutgoingX(5, 12);
                SaveOutgoingX(3, 13);
                SaveOutgoingX(2, 14);
                SaveOutgoingX(4, 15);
                owner.MoveToX0(XRegisterTag, 7);
                var at = EmitBranchCall(create, location);
                SaveOutgoingX(0, 3);
                ReloadOutgoingY(14, 0);
                at = EmitBranchCall(load, at);
                EmitTupleArityGuard(0, 2, badPair.Label);
                EmitRangeProjection(0, 1, 2);
                EmitReceiverSelf(1);
                owner.EmitTuplePart(0, 0, 2);
                owner.MoveToX0(XRegisterTag, 1);
                ReloadOutgoingY(8, 1);
                owner.EmitSlotKills([8]);
                at = EmitBranchCall(choose, at);
                SaveOutgoingX(0, 8);
                ReloadOutgoingY(11, 0);
                at = EmitBranchCall(produce, at);
                SaveEventField(14, savedSession.Index, 1);
                SaveOutgoingX(0, 0);
                owner.EmitRecordTest(
                    badProjection.Label,
                    YRegisterTag,
                    1,
                    Term.A(projection.Name),
                    projection.Arity
                );
                EmitSavedRecordField(1, projection.Index, 4);
                EmitSavedRecordField(4, 0, 5);
                EmitSavedRecordField(15, left.Index, 0);
                EmitSavedRecordField(15, right.Index, 1);
                EmitSavedRecordField(15, more.Index, 9);
                EmitSavedRecordField(15, last.Index, 10);
                SaveEventField(14, savedValues.Index, 15);
                ReloadOutgoingY(0, 8);
                ReloadOutgoingY(3, 6);
                ReloadOutgoingY(8, 7);
                ReloadOutgoingY(11, 3);
                ReloadOutgoingY(15, 2);
                owner.EmitSlotKills([4]);
                at = EmitBranchCall(build, at);
                ReloadOutgoingY(6, 2);
                ReloadOutgoingY(7, 1);
                owner.EmitSlotKills([7]);
                at = EmitBranchCall(refine, at);
                ReloadOutgoingY(8, 1);
                SaveOutgoingX(0, 8);
                ReloadOutgoingY(6, 2);
                EmitBranchCall(augment, at);
                SaveOutgoingX(0, 7);
                var header = optionalField.Field;
                owner.EmitRecordTest(
                    badRequest.Label,
                    YRegisterTag,
                    8,
                    Term.A(header.Name),
                    header.Arity
                );
                EmitSavedRecordField(8, header.Index, 0);
            }

            void After()
            {
                ReloadOutgoingY(15, 1);
                owner.EmitSlotKills([8, 15]);
                var at = EmitBranchCall(refresh, CallLocation(augment, location));
                SaveEventField(14, contextValue.Index, 8);
                owner.EmitRecordTest(
                    badEnv.Label,
                    YRegisterTag,
                    8,
                    Term.A(nested.Name),
                    nested.Arity
                );
                EmitOwnedRecordHeap(nested.Arity + 1, 1);
                EmitOwnedRecordUpdate(
                    nested.Arity,
                    YRegisterTag,
                    8,
                    1,
                    [(edit.Index, YRegisterTag, 6, null)]
                );
                owner.EmitRecordTest(
                    badState.Label,
                    YRegisterTag,
                    2,
                    state.Tag,
                    state.Width
                );
                EmitOwnedRecordHeap(state.Width + 1, 2);
                EmitActionColumns(
                    stateUpdate,
                    YRegisterTag,
                    2,
                    1,
                    (environment.Index, XRegisterTag, 1, TupleTypeBits),
                    (valueField.Index, XRegisterTag, 0, 0)
                );
                ReloadOutgoingY(10, 2);
                owner.EmitConstant(queueName, 3);
                ReloadOutgoingY(7, 0);
                owner.EmitSlotKills([2, 6, 7]);
                owner.EmitCallLine(queue, at);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, enqueue.Count);
                SaveOutgoingX(0, 7);
                ReloadOutgoingY(9, 0);
                at = EmitBranchCall(derive, CallLocation(queue, at));
                SaveOutgoingX(0, 6);
                at = EmitBranchCall(define, at);
                SaveOutgoingX(0, 4);
                EmitTupleArityGuard(0, 2, badCapture.Label);
                EmitRangeProjection(0, 0, 2);
                owner.Op(TryEnter, YRegisterTag, 15);
                owner.Operand(LabelTag, handler.Label);
                ReloadOutgoingY(7, 0);
                owner.EmitSlotKills([7]);
                at = EmitBranchCall(submit, at);
                EmitSavedRecordField(4, 1, 1);
                owner.EmitSlotKills([4]);
                owner.Op(CallFun, BeamWire.UnsignedTag, 1);
                owner.EmitConstant(sendName, 2);
                ReloadOutgoingY(10, 1);
                owner.EmitCallLine(send, at);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, transfer.Count);
                EmitTupleArityGuard(0, 2, badResult.Label);
                owner.EmitTuplePart(0, 0, 1);
                delivered.Check(this, 1, badResult.Label);
                EmitOwnedRecordHeap(modified.Arity + 1, 2);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.IsMapKey, 2));
                owner.LiteralOperand(probe);
                owner.EmitTypedRegister(11, MapTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordUpdate(
                    modified.Arity,
                    YRegisterTag,
                    8,
                    2,
                    [(field.Index, YRegisterTag, 6, null)]
                );

                owner.Op(IsMap, LabelTag, badChange.Label);
                owner.Operand(YRegisterTag, 5);
                EmitMapInstruction(
                    false,
                    0,
                    5,
                    3,
                    2,
                    sourceTag: YRegisterTag
                );
                foreach (var keyAtom in new[] { a, b }.OrderBy(item => item, AtomDispatchOrder))
                {
                    owner.LiteralOperand(keyAtom);
                    owner.Operand(keyAtom.Equals(a) ? YRegisterTag : XRegisterTag, 0);
                }
                owner.EmitTuplePart(1, from.Index, 3);
                owner.EmitRecordTest(
                    badExtension.Label,
                    XRegisterTag,
                    3,
                    Term.A(extension.Name),
                    extension.Arity
                );
                EmitOwnedRecordHeap(extension.Arity + 1, 4);
                EmitActionColumns(
                    extension,
                    XRegisterTag,
                    3,
                    0,
                    (direct.Index, YRegisterTag, 3, 0),
                    (table.Index, XRegisterTag, 0, MapTypeBits)
                );
                owner.EmitTuplePart(1, access.Index, 3);
                owner.EmitRecordTest(
                    badInner.Label,
                    XRegisterTag,
                    3,
                    Term.A(inner.Name),
                    inner.Arity
                );
                EmitOwnedRecordHeap(inner.Arity + state.Width + 2, 4);
                EmitOwnedRecordUpdate(
                    inner.Arity,
                    XRegisterTag,
                    3,
                    3,
                    [(targetField.Index, YRegisterTag, 13, null)]
                );
                EmitActionColumnsTo(
                    update,
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    11,
                    (stored.Index, XRegisterTag, 2, TupleTypeBits),
                    (embedded.Index, XRegisterTag, 0, TupleTypeBits),
                    (saved.Index, YRegisterTag, 1, TupleTypeBits),
                    (target.Index, XRegisterTag, 3, TupleTypeBits)
                );
                ReloadOutgoingY(9, 0);
                owner.EmitSlotKills([0, 1, 3, 5, 6, 8, 9]);
                at = EmitBranchCall(pick, CallLocation(send, at));
                EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(action);
                owner.Operand(YRegisterTag, 12);
                owner.LiteralOperand(value);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 3);
                ReloadOutgoingY(10, 4);
                ReloadOutgoingY(11, 2);
                owner.EmitConstant(method, 5);
                owner.EmitConstant(signal, 1);
                owner.EmitSlotKills([10, 11, 12]);
                owner.EmitCallLine(dispatch, at);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, arguments.Count);
                owner.Op(TryEnd, YRegisterTag, 15);
                owner.EmitFrameReturn(16);
            }

            void Handler()
            {
                owner.Op(TryCase, YRegisterTag, 15);
                owner.EmitAtomTest(
                    0,
                    kind.Name,
                    propagate.Label,
                    AtomTypeBits
                );
                EmitTupleArityGuard(1, 2, propagate.Label);
                owner.EmitTuplePart(1, 1, 0);
                failure.Check(this, 0, propagate.Label);
                owner.EmitTuplePart(1, 0, 3);
                owner.Op(ExactEqualTest, LabelTag, propagate.Label);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(YRegisterTag, 2);
                EmitSavedRecordField(14, originalField.Index, 1);
                owner.EmitRecordTest(
                    badRecovery.Label,
                    XRegisterTag,
                    1,
                    Term.A(backup.Name),
                    backup.Arity
                );
                EmitOwnedRecordHeap(backup.Arity + state.Width + 2, 2);
                EmitOwnedRecordUpdate(
                    backup.Arity,
                    XRegisterTag,
                    1,
                    1,
                    [(restoredField.Index, YRegisterTag, 13, null)]
                );
                EmitOwnedRecordUpdate(
                    state.Width,
                    YRegisterTag,
                    14,
                    2,
                    [(rollback.Index, XRegisterTag, 1, null)],
                    operandType: TupleTypeBits
                );
                owner.EmitConstant(reason, 1);
                EmitPreparedFrameTail(new EntryCall(
                    handle,
                    handle.Module,
                    [],
                    []
                ), location, 16);
            }
        }
    }
}
