using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool PlanAlternativePayloads(
            CursorFlow flow,
            Clause[] rows,
            CursorBlock entry,
            CursorBlock miss,
            Dictionary<Term, CursorBlock> exits
        )
        {
            var variants = rows.Where(row => ReadActionShape(row.Patterns[1]) is not null).ToArray();
            var keys = new SortedDictionary<Atom, (Clause Row, CursorBlock Target)>(AtomDispatchOrder);
            foreach (var row in rows.Where(row => ReadActionShape(row.Patterns[1]) is null))
            {
                if (row.Patterns[1] is not Erlang.Pattern.Literal { Value: Atom tag }
                    || !keys.TryAdd(tag, (row, new CursorBlock { Incoming = true })))
                {
                    return false;
                }
            }

            if (!owner.CoreMapCallsEnabled || variants.Length != 2 || keys.Count == 0)
            {
                return false;
            }

            var selector = new CursorBlock { Incoming = true };
            entry.Emit = () =>
            {
                owner.Op(IsTuple, LabelTag, selector.Label);
                owner.Operand(XRegisterTag, 1);
            };
            var tuple = new CursorBlock();
            flow.Place(tuple);
            if (!PlanActionFlags(
                flow,
                variants,
                tuple,
                miss,
                true
            )
                && !PlanProjectedAction(
                    flow,
                    variants,
                    tuple,
                    miss,
                    true
                ))
            {
                return false;
            }

            flow.Place(selector);
            if (keys.Count == 1)
            {
                selector.Emit = () => owner.EmitAtomTest(1, keys.First().Key.Name, miss.Label);
            }
            else
            {
                selector.Emit = () => owner.EmitMembershipSelect(1, miss.Label,
                    keys.Select(pair => ((Term)pair.Key, pair.Value.Target.Label)));
            }

            foreach (var (row, block) in keys.Values.Reverse())
            {
                if (keys.Count > 1)
                {
                    block.Emit = () => { };
                    flow.Place(block);
                }
                if (row.Patterns[2] is Erlang.Pattern.Variable)
                {
                    if (!PlanActionReset(flow, row))
                    {
                        return false;
                    }
                }
                else if (!PlanKeyedAction(
                    flow,
                    row,
                    miss,
                    exits
                ))
                {
                    return false;
                }
            }

            return true;
        }

        private CursorBlock ShareActionReturn(CursorFlow flow, Dictionary<Term, CursorBlock> exits, Term key)
        {
            if (!exits.TryGetValue(key, out var target))
            {
                target = new CursorBlock(() =>
                {
                    EmitOwnedRecordHeap(3, 3);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(key);
                    owner.Operand(XRegisterTag, 2);
                    owner.instructions.WriteByte(Return);
                })
                {
                    Incoming = true
                };
                exits.Add(key, target);
            }

            flow.Place(target);

            return target;
        }

        private (ActionShape Owner, int Column, Erlang.Pattern.Variable Left, Erlang.Pattern.Variable Right)? ReadNestedPairSource(Pattern shape)
        {
            if (ReadActionShape(shape) is not
                {
                    Alias: null, Members: [
                    {
                        Shape: Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable right, var discarded] }]
                        }
                    } column]
                } record || !IsWildcard(discarded) || !DistinctBindings(left, right))
            {
                return null;
            }

            return (record, column.Index, left, right);
        }

        private bool PlanActionCleanup(
            CursorFlow flow,
            CursorBlock entry,
            Clause row,
            CursorBlock miss,
            Dictionary<Term, CursorBlock> exits
        )
        {
            if (!IsWildcard(row.Patterns[1]) || ReadActionShape(row.Patterns[2]) is not
                {
                    Alias: { } state, Members: [{ Shape: Erlang.Pattern.Variable nested } context, { Shape: Erlang.Pattern.Variable table } column]
                } record
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                        {
                            Value: Expr.Variable selected, Clauses: [
                            {
                                Guard: null, Patterns: [var shape], Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Call setup, Expr.Case
                                    {
                                        Value: Expr.Call
                                        {
                                            Module: ErlangModuleNames.Module, Function: ErlangModuleNames.IsMapKey, DynamicRemote: false,
                                            Arguments: [var testKey, Expr.Variable inspected]
                                        } test,
                                        Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                            Body: Expr.Variable same
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                            Body: Expr.Sequence
                                            {
                                                Items: [
                                                    Expr.Match
                                                {
                                                    Pattern: Erlang.Pattern.Variable changed,
                                                    Value: Expr.Call
                                                    {
                                                        Module: "maps", Function: "remove", DynamicRemote: false,
                                                        Arguments: [var deleteKey, Expr.Variable input]
                                                    } remove
                                                },
                                                    Expr.RecordUpdate { Fields: [{ Value: Expr.Variable stored } field] } update
                                                ]
                                            }
                                        }
                                        ]
                                    }
                                ]
                                }
                            },
                            { Guard: null, Patterns: [var fallback], Body: Expr.Variable retained }
                        ]
                        }
                    },
                    Expr.Tuple { Items: [var tag, Expr.Variable returned] }
                ]
                }
                || !IsWildcard(fallback) || !record.Matches(update) || selected.Name != nested.Name
                || ReadNestedPairSource(shape) is not { } pair || !MatchesVariables(setup.Arguments, pair.Left, pair.Right)
                || !BindActionCall(ref setup) || !DistinctBindings(
                    state,
                    nested,
                    table,
                    result,
                    changed,
                    pair.Left,
                    pair.Right
                )
                || inspected.Name != table.Name || input.Name != table.Name || retained.Name != state.Name || same.Name != state.Name
                || stored.Name != changed.Name || result.Name != returned.Name
                || !TryFoldSourceConstant(testKey, out var key) || !TryFoldSourceConstant(deleteKey, out var deletion)
                || !TryFoldSourceConstant(tag, out var response))
            {
                return false;
            }

            var leave = new CursorBlock { Incoming = true };
            flow.Place(leave);
            var done = ShareActionReturn(flow, exits, response);
            entry.Emit = () =>
            {
                record.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, context.Index, 0);
                pair.Owner.Check(this, 0, done.Label);
                owner.EmitTuplePart(0, pair.Column, 0);
                owner.EmitTupleCheck(0, 2, done.Label);
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitTupleCheck(1, 2, done.Label);
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                owner.EmitTuplePart(1, 0, 1);
                owner.EmitTuplePart(0, 0, 0);
                var at = EmitBranchCall(setup, location);
                owner.EmitTuplePart(
                    0,
                    column.Index,
                    0,
                    YRegisterTag
                );
                owner.EmitCallLine(test, at);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.IsMapKey, 2));
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitAtomTest(1, ErlangBooleanAtoms.True, leave.Label);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(deletion, 0);
                EmitBranchCall(remove, CallLocation(test, at));
                EmitOwnedRecordHeap(record.Width + 1 + 3, 1);
                EmitOwnedRecordUpdate(
                    record.Width,
                    YRegisterTag,
                    0,
                    0,
                    [(field.Index, XRegisterTag, 0, null)],
                    operandType: MapTypeBits
                );
                EmitActionStatePair(
                    response,
                    XRegisterTag,
                    0,
                    1
                );
            };
            leave.Emit = () =>
            {
                EmitOwnedRecordHeap(3, 0);
                EmitActionStatePair(
                    response,
                    YRegisterTag,
                    0,
                    1
                );
            };

            return true;
        }

        private void EmitActionStatePair(
            Term key,
            int tag,
            int value,
            int frame
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(tag, value);
            owner.EmitFrameReturn(frame);
        }

        private void EmitDefaultMapError(
            int sourceTag,
            int register,
            int? frame,
            bool emitLine = true
        )
        {
            EmitBadMapTuple(register, sourceTag);
            if (emitLine)
            {
                owner.EmitLine(default);
            }

            owner.Op(frame.HasValue ? TailExternalCallWithFrame : TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            if (frame.HasValue)
            {
                owner.Operand(BeamWire.UnsignedTag, frame.Value);
            }
        }

        private static (Atom Key, Term Fallback)? ActionDefault(Expr expression, Erlang.Pattern.Variable field) =>
            expression is Expr.Call
            {
                Module: "maps", Function: "get", DynamicRemote: false,
                Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable input, var other]
            } && input.Name == field.Name && TryFoldSourceConstant(other, out var value) ? (key, value) : null;

        private bool PlanKeyedAction(
            CursorFlow flow,
            Clause row,
            CursorBlock miss,
            Dictionary<Term, CursorBlock> exits
        )
        {
            if (ReadActionShape(row.Patterns[2]) is not
                {
                    Alias: { } state, Members: [var context, { Shape: Erlang.Pattern.Variable options } config,
                    { Shape: Erlang.Pattern.Variable nested } part, { Shape: Erlang.Pattern.Variable old } column]
                } record || ReadNestedPairSource(context.Shape) is not { } source
                || row.Body is not Expr.Case
                {
                    Value: var lookup, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal sentinel], Body: Expr.Case
                        {
                            Value: Expr.Call decide, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                Body: Expr.Tuple { Items: [var first, Expr.Variable kept] }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                            Expr.Match { Pattern: Erlang.Pattern.Variable argument, Value: var load },
                                            Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable initial,
                                        Value: Expr.Call { Arguments: [var seed, Expr.Variable variable] } prepare
                                    },
                                            Expr.Match { Pattern: Erlang.Pattern.Variable fresh, Value: var map },
                                            Expr.Tuple
                                    {
                                        Items: [var head, var target, Expr.RecordUpdate
                                        {
                                            Fields: [
                                            { Value: Expr.RecordUpdate { Fields: [var field] } change } update,
                                            { Value: Expr.Variable stored } replacement
                                            ]
                                        } patch]
                                    }
                                        ]
                                }
                            }
                                ]
                        } choice
                    },
                    { Guard: null, Patterns: [var other], Body: Expr.Tuple { Items: [var second, Expr.Variable same] } }
                    ]
                }
                || !IsWildcard(other) || ActionDefault(lookup, old) is not { } previous || !sentinel.Value.Equals(previous.Fallback)
                || !MatchesVariables(decide.Arguments, source.Left, source.Right) || kept.Name != state.Name || same.Name != state.Name
                || !TryFoldSourceConstant(first, out var response) || !TryFoldSourceConstant(second, out var also) || !response.Equals(also)
                || !DistinctBindings(
                    state,
                    options,
                    nested,
                    old,
                    source.Left,
                    source.Right,
                    argument,
                    initial,
                    fresh
                )
                || variable.Name != argument.Name || stored.Name != fresh.Name || !record.Matches(patch)
                || !IsEventUpdate(change, nested) || ReadActionMap(map, initial, old.Name) is not { } edit
                || ActionDefault(load, options) is not { } get || !TryFoldSourceConstant(seed, out var key)
                || !TryFoldSourceConstant(head, out var marker) || !TryFoldSourceConstant(target, out var mode)
                || !TryFoldSourceConstant(field.Value, out var value) || !BindActionCall(ref decide) || !BindActionCall(ref prepare))
            {
                return false;
            }

            var badRecord = ActionFailure(flow, change, 1);
            var invalid = new CursorBlock(() => EmitCaseEnd(CaseSourceLocation(choice))) { Incoming = true };
            flow.Fail(invalid);
            var inspect = new CursorBlock { Incoming = true };
            var accept = new CursorBlock { Incoming = true };
            var replace = new CursorBlock { Incoming = true };
            var fallback = new CursorBlock(() => owner.EmitConstant(get.Fallback, 1)) { Incoming = true };
            var build = new CursorBlock { Incoming = true };
            var badMap = ActionMapError(edit.Change, 0, 2);
            var badOptions = new CursorBlock(() => EmitDefaultMapError(XRegisterTag, 0, 2)) { Incoming = true };
            var badInput = new CursorBlock(() => EmitDefaultMapError(
                XRegisterTag,
                0,
                null,
                false
            ))
            { Incoming = true };
            var start = new CursorBlock();
            foreach (var block in new[] { start, inspect, accept, replace, fallback, build, badMap, badOptions, badInput })
            {
                flow.Place(block);
            }

            var done = ShareActionReturn(flow, exits, response);
            start.Emit = () =>
            {
                record.Check(this, 2, miss.Label);
                owner.EmitTuplePart(2, context.Index, 3);
                source.Owner.Check(this, 3, miss.Label);
                owner.EmitTuplePart(3, source.Column, 3);
                owner.EmitTupleCheck(3, 2, miss.Label);
                owner.EmitTuplePart(3, 1, 4);
                owner.EmitTupleCheck(4, 2, miss.Label);
                owner.EmitTuplePart(2, column.Index, 0);
                EmitMapTest(0, badInput.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    inspect.Label,
                    (previous.Key, XRegisterTag, 1)
                );
                owner.Op(ExactEqualTest, LabelTag, done.Label);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(sentinel.Value);
            };
            inspect.Emit = () =>
            {
                EmitFrameAllocation(5, 2);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(2, 1);
                owner.EmitTuplePart(4, 0, 1);
                owner.EmitTuplePart(3, 0, 0);
                EmitBranchCall(decide, location);
                owner.EmitAtomSelection(
                    0,
                    invalid.Label,
                    ErlangBooleanAtoms.False,
                    replace.Label,
                    ErlangBooleanAtoms.True,
                    accept.Label
                );
            };
            accept.Emit = () =>
            {
                EmitOwnedRecordHeap(3, 0);
                EmitActionStatePair(
                    response,
                    YRegisterTag,
                    1,
                    2
                );
            };
            replace.Emit = () =>
            {
                owner.EmitTuplePart(
                    1,
                    config.Index,
                    0,
                    YRegisterTag
                );
                EmitMapTest(0, badOptions.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    fallback.Label,
                    (get.Key, XRegisterTag, 1)
                );
                JumpTo(build.Label);
            };
            build.Emit = () =>
            {
                owner.EmitConstant(key, 0);
                EmitBranchCall(prepare, CallLocation(decide, location));
                EmitMapTest(0, badMap.Label);
                EmitMapInstruction(
                    false,
                    0,
                    0,
                    1,
                    1
                );
                owner.LiteralOperand(edit.Key);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTuplePart(
                    1,
                    part.Index,
                    1,
                    YRegisterTag
                );
                EmitDetailRecordTest(
                    1,
                    change.Arity,
                    Term.A(change.Name),
                    badRecord.Label
                );
                EmitOwnedRecordHeap(change.Arity + record.Width + 2 + 4, 2);
                EmitOwnedRecordUpdate(
                    change.Arity,
                    XRegisterTag,
                    1,
                    1,
                    [(field.Index, 0, 0, value)]
                );
                EmitActionColumns(
                    patch,
                    YRegisterTag,
                    1,
                    0,
                    (update.Index, XRegisterTag, 1, TupleTypeBits),
                    (replacement.Index, XRegisterTag, 0, MapTypeBits)
                );
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(marker);
                owner.LiteralOperand(mode);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(2);
            };

            return true;
        }
    }
}
