using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRequestArities(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses.Count < 3
                || function.Clauses.Any(row => row.Guard is not null)
                || function.Clauses[^1] is not
                {
                    Patterns: [Erlang.Pattern.Variable kind, Erlang.Pattern.Variable payload, Erlang.Pattern.Variable current],
                    Body: Expr.Call fallback
                } || !DistinctBindings(kind, payload, current) || !MatchesVariables(
                    fallback.Arguments,
                    kind,
                    payload,
                    current
                )
                || !BindActionCall(ref fallback))
            {
                return false;
            }

            // Disjoint first-column atoms and tuple tags permit a single
            // split. Within a tuple tag, split the second column by arity.
            var atoms = new SortedDictionary<Atom, CursorBlock>(AtomDispatchOrder);
            var tuples = new Dictionary<int, Clause>();
            ActionShape? head = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns[0] is Erlang.Pattern.Literal { Value: Atom key })
                {
                    if (!atoms.TryAdd(key, new CursorBlock { Incoming = atoms.Count > 0 }))
                    {
                        return false;
                    }
                }
                else if (ReadActionShape(row.Patterns[0]) is
                { Alias: null, Width: 2, Members: [{ Shape: Erlang.Pattern.Variable }] } envelope
                    && row.Patterns[1] is Erlang.Pattern.Tuple { Items.Count: 2 or 3 } item
                    && (head is null || envelope.Tag.Equals(head.Tag)) && tuples.TryAdd(item.Items.Count, row))
                {
                    head = envelope;
                }
                else
                {
                    return false;
                }
            }
            if (head is null || !tuples.TryGetValue(2, out var simple) || !tuples.TryGetValue(3, out var rich))
            {
                return false;
            }

            var flow = new CursorFlow();
            var miss = new CursorBlock(() => EmitPreparedTail(fallback, location)) { Incoming = true };
            var select = new CursorBlock { Incoming = true };
            var shortEntry = new CursorBlock { Incoming = true };
            var longEntry = new CursorBlock { Incoming = true };
            flow.Place(new CursorBlock(() =>
            {
                if (atoms.Count != 0)
                {
                    owner.Op(IsTuple, LabelTag, select.Label);
                    owner.Operand(XRegisterTag, 0);
                }
                head.Check(
                    this,
                    0,
                    miss.Label,
                    atoms.Count != 0
                );
                owner.EmitTupleArityDispatch(
                    miss.Label,
                    [(2, shortEntry.Label), (3, longEntry.Label)],
                    register: 1,
                    project: () => owner.EmitTuplePart(0, 1, 3)
                );
            }));
            flow.Place(longEntry);
            if (!PlanExtendedRequest(
                flow,
                rich,
                longEntry,
                miss,
                head.Tag
            ))
            {
                return false;
            }
            flow.Place(shortEntry);
            if (!PlanShortRequest(
                flow,
                simple,
                shortEntry,
                miss
            )
                && !PlanProjectedRequest(
                    flow,
                    simple,
                    shortEntry,
                    miss
                )
                && !PlanProtectedRequest(
                    flow,
                    simple,
                    shortEntry,
                    miss
                ))
            {
                return false;
            }

            if (atoms.Count > 0)
            {
                select.Emit = () =>
                {
                    if (atoms.Count == 1)
                    {
                        owner.EmitAtomTest(0, atoms.First().Key.Name, miss.Label);
                    }
                    else
                    {
                        owner.EmitMembershipSelect(0, miss.Label, atoms.Select(pair => ((Term)pair.Key, pair.Value.Label)));
                    }
                };
                flow.Place(select);
                foreach (var (key, block) in atoms.Reverse())
                {
                    var row = function.Clauses.First(item => item.Patterns[0] is Erlang.Pattern.Literal literal && key.Equals(literal.Value));
                    block.Incoming = atoms.Count > 1;
                    block.Emit = ReadSimpleEventAction(row) ?? ReadProjectedLiteralRequest(row, miss);
                    flow.Place(block);
                }
            }
            flow.Place(miss);

            return flow.Write(this);
        }

        private Action? ReadProjectedLiteralRequest(Clause row, CursorBlock miss)
        {
            if (ReadActionShape(row.Patterns[2]) is not { Alias: { } state } stateShape
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var literal },
                        Expr.Call { Arguments: [Expr.Variable first, var key, Expr.Variable last] } call
                    ]
                } || !DistinctBindings(state, result) || first.Name != result.Name || last.Name != state.Name
                || ReadCheckedEventConstant(literal) is not { } value || ReadCheckedEventConstant(key) is not { } selector
                || !BindActionCall(ref call))
            {
                return null;
            }
            var checks = new List<Action>();
            if (!Project(row.Patterns[1], 1) || !Project(stateShape, 2))
            {
                return null;
            }

            return () =>
            {
                foreach (var check in checks)
                {
                    check();
                }
                owner.EmitConstant(selector, 1);
                owner.EmitConstant(value, 0);
                EmitPreparedTail(call, location);
            };

            bool Project(object element, int source)
            {
                if (element is Pattern shape && ReadClosedTuplePatternLiteral(shape) is { } term)
                {
                    checks.Add(() =>
                    {
                        owner.Op(ExactEqualTest, LabelTag, miss.Label);
                        owner.Operand(XRegisterTag, source);
                        owner.LiteralOperand(term);
                    });

                    return true;
                }
                var record = element as ActionShape ?? (element is Pattern p ? ReadActionShape(p) : null);
                if (record is not { Members: [var field] } || source != 2 && record.Alias is not null)
                {
                    return false;
                }
                checks.Add(() =>
                {
                    record.Check(this, source, miss.Label);
                    owner.EmitTuplePart(source, field.Index, 3);
                });

                return Project(field.Shape, 3);
            }
        }

        private sealed record RequestOverride(
            Expr.Call Probe,
            Term Key,
            Term Test,
            Term Replacement,
            ActionShape Nested,
            int Source,
            int Field,
            int Destination,
            int MapField
        );

        private RequestOverride? ReadRequestOverride(
            ActionField? extra,
            Expr? item,
            Expr.RecordUpdate update,
            Erlang.Pattern.Variable options,
            HashSet<string> names
        )
        {
            if (extra is null || ReadActionShape(extra.Shape) is not { Alias: { } retained, Members.Length: 0 } nested
                || item is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable selected,
                    Value: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var key, Expr.Variable input] } lookup,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal test], Body: var replacement },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }
                        ]
                    }
                } || !BindOnce(
                    names,
                    retained,
                    selected,
                    other
                )
                || !ReadsMapGet(lookup) || input.Name != options.Name || other.Name != same.Name
                || !TryFoldSourceConstant(key, out var literal) || !TryFoldSourceConstant(replacement, out var changed)
                || update.Fields.Count != 3 || update.Fields.FirstOrDefault(field => field.Value is Expr.RecordUpdate) is not
                { Value: Expr.RecordUpdate { Fields: [{ Value: Expr.Variable value } field] } edit } column
                || !nested.Matches(edit) || value.Name != selected.Name
                || update.Fields.FirstOrDefault(field => field.Value is Expr.Variable) is not
                { Value: Expr.Variable projected } map || projected.Name != options.Name)
            {
                return null;
            }

            return new(
                lookup,
                literal,
                test.Value,
                changed,
                nested,
                extra.Index,
                field.Index,
                column.Index,
                map.Index
            );
        }

        private bool PlanExtendedRequest(
            CursorFlow flow,
            Clause row,
            CursorBlock entry,
            CursorBlock miss,
            Atom origin
        )
        {
            if (row is not
                {
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable sender] },
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Literal { Value: Atom envelope },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable change, Erlang.Pattern.Variable addon] },
                            Erlang.Pattern.Variable time
                        ]
                    },
                        var basis
                    ],
                    Body: Expr.Try
                    {
                        Clauses.Count: 0, After: null,
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable options, Value: Expr.Call load },
                                Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call apply },
                                .., Expr.Call
                            {
                                Arguments: [
                                        Expr.Tuple { Items: [Expr.Literal from, Expr.Variable user] },
                                        Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable duration] },
                                        Expr.RecordUpdate update
                                    ]
                            } retry
                            ] steps
                        },
                        Catches: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var unused] }],
                            Body: Expr.Tuple
                            {
                                Items: [
                                var stop, var message,
                                Expr.Tuple
                                {
                                    Items: [
                                    var envelopeTag, Expr.Variable answer,
                                    Expr.Tuple { Items: [var errorTag, Expr.Variable detail] }
                                ]
                                },
                                Expr.Variable original
                            ]
                            }
                        }]
                    }
                } || !IsEffectWildcard(unused) || steps.Count is not (3 or 4)
                || ReadActionShape(basis) is not
                {
                    Alias: { } state, Members: [
                        var context, { Shape: Erlang.Pattern.Variable input } first, { Shape: Erlang.Pattern.Variable previous } second, ..
                    ] fields
                } record || fields.Length != steps.Count
                || ReadActionShape(context.Shape) is not
                { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable mode } modeField] } nested
                || !record.Matches(update, result)
                || update.Fields.FirstOrDefault(field => field.Value is Expr.Call) is not { Value: Expr.Call compute } target
                || !MatchesVariables(
                    load.Arguments,
                    change,
                    mode,
                    input
                )
                || !MatchesVariables(
                    apply.Arguments,
                    options,
                    mode,
                    state
                )
                || !MatchesVariables(compute.Arguments, addon, previous)
                || !BindActionCall(ref load) || !BindActionCall(ref apply)
                || !BindActionCall(ref retry) || !BindActionCall(ref compute)
                || !origin.Equals(from.Value) || !envelope.Equals(tag.Value)
                || user.Name != sender.Name || duration.Name != time.Name || answer.Name != sender.Name
                || detail.Name != reason.Name || original.Name != state.Name
                || !TryFoldSourceConstant(stop, out var resultTag)
                || !TryFoldSourceConstant(message, out var constant)
                || !TryFoldSourceConstant(envelopeTag, out var reply)
                || !TryFoldSourceConstant(errorTag, out var error))
            {
                return false;
            }
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                state,
                sender,
                change,
                addon,
                time,
                mode,
                input,
                previous
            )
                || IsWildcard(reason) || names.Contains(reason.Name) || !BindOnce(names, options, result))
            {
                return false;
            }

            var extra = steps.Count == 4 ? ReadRequestOverride(
                fields[3],
                steps[2],
                update,
                options,
                names
            ) : null;
            if (steps.Count == 4 ? extra is null || extra.Nested.Alias?.Name == reason.Name : update.Fields.Count != 1)
            {
                return false;
            }

            int slots = extra is null ? 7 : 9;
            int role = extra is null ? 0 : 1;
            int caller = slots - 4;
            int saved = slots - 3;
            int token = slots - 1;
            int pending = slots - 6;
            var join = new CursorBlock { Incoming = extra is not null };
            var handled = new CursorBlock { Incoming = true };
            var propagate = new CursorBlock { Incoming = true };
            var failure = new CursorBlock(() =>
            {
                owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
                owner.Op(BadRecord, YRegisterTag, role);
            })
            {
                Incoming = true
            };
            flow.Fail(failure);
            entry.Emit = () =>
            {
                owner.EmitTuplePart(1, 0, 4);
                owner.EmitTuplePart(1, 2, 5);
                owner.EmitAtomTest(4, envelope.Name, miss.Label);
                owner.EmitTuplePart(1, 1, 4);
                EmitTupleArityGuard(4, 2, miss.Label);
                owner.frameEntryTupleReads.Add((entry.Label, 4, 1, 6));
                owner.EmitTuplePart(4, 1, 6);
                record.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, context.Index, 7);
                nested.Check(this, 7, miss.Label);
                if (extra is not null)
                {
                    owner.EmitTuplePart(2, extra.Source, 8);
                    extra.Nested.Check(this, 8, miss.Label);
                }
                owner.EmitTuplePart(7, modeField.Index, 1);
                owner.EmitTuplePart(2, first.Index, 7);
                owner.EmitTuplePart(4, 0, 4);
                EmitFrameAllocation(extra is null ? 8 : 9, slots);
                EmitFrameInitialization(0, role);
                SaveOutgoingX(1, role);
                if (extra is not null)
                {
                    SaveOutgoingX(8, 2);
                }
                SaveOutgoingX(6, pending);
                SaveOutgoingX(5, caller - 1);
                SaveOutgoingX(3, caller);
                SaveOutgoingX(2, saved);
                SaveOutgoingX(0, saved + 1);
                owner.Op(TryEnter, YRegisterTag, token);
                owner.Operand(LabelTag, handled.Label);
                owner.MoveRegister(
                    XRegisterTag,
                    7,
                    XRegisterTag,
                    2
                );
                owner.MoveToX0(XRegisterTag, 4);
                var at = EmitBranchCall(load, location);
                if (extra is not null)
                {
                    SaveOutgoingX(0, 0);
                }
                ReloadOutgoingY(role, 1);
                ReloadOutgoingY(saved, 2);
                owner.EmitSlotKills([role]);
                at = EmitBranchCall(apply, at);
                SaveOutgoingX(0, role);
                if (extra is not null)
                {
                    owner.EmitCallLine(extra.Probe, at);
                    owner.Op(BifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
                    owner.LiteralOperand(extra.Key);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    owner.Op(ExactEqualTest, LabelTag, join.Label);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(extra.Test);
                    owner.EmitConstant(extra.Replacement, 0);
                }
            };

            join.Emit = () =>
            {
                if (extra is not null)
                {
                    EmitOwnedRecordHeap(extra.Nested.Width + 1, 1);
                    EmitOwnedRecordUpdate(
                        extra.Nested.Width,
                        YRegisterTag,
                        2,
                        2,
                        [(extra.Field, XRegisterTag, 0, null)],
                        targetTag: YRegisterTag
                    );
                }
                EmitSavedRecordField(saved, second.Index, 1);
                ReloadOutgoingY(pending, 0);
                owner.EmitSlotKills([pending]);
                var at = EmitBranchCall(compute, CallLocation(extra?.Probe ?? apply, location));
                owner.EmitRecordTest(
                    failure.Label,
                    YRegisterTag,
                    role,
                    record.Tag,
                    record.Width
                );
                EmitOwnedRecordHeap(record.Width + 1 + 3, 1);
                if (extra is null)
                {
                    EmitOwnedRecordUpdate(
                        record.Width,
                        YRegisterTag,
                        role,
                        0,
                        [(target.Index, XRegisterTag, 0, null)]
                    );
                }
                else
                {
                    EmitActionColumns(
                        update,
                        YRegisterTag,
                        role,
                        0,
                        (target.Index, XRegisterTag, 0, 0),
                        (extra.MapField, YRegisterTag, 0, MapTypeBits),
                        (extra.Destination, YRegisterTag, 2, TupleTypeBits)
                    );
                }
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(envelope);
                owner.Operand(YRegisterTag, caller - 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(saved + 1, 0);
                owner.EmitSlotKills([.. Enumerable.Range(0, pending), caller - 1, saved + 1]);
                EmitBranchCall(retry, at);
                owner.Op(TryEnd, YRegisterTag, token);
                owner.EmitFrameReturn(slots);
            };
            flow.Place(join);
            handled.Emit = () =>
            {
                owner.Op(TryCase, YRegisterTag, token);
                owner.EmitAtomTest(
                    0,
                    kind.Name,
                    propagate.Label,
                    AtomTypeBits
                );
                EmitOwnedRecordHeap(3 + 4 + 5, 2);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(error);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(reply);
                owner.Operand(YRegisterTag, caller);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 4);
                owner.LiteralOperand(resultTag);
                owner.LiteralOperand(constant);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, saved);
                owner.EmitFrameReturn(slots);
            };
            flow.Place(handled);
            propagate.Emit = () =>
            {
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            };
            flow.Place(propagate);

            return true;
        }
    }
}
