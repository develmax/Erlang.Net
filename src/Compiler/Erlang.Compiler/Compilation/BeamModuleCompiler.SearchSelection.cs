using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record EnvelopeColumn(Term Key, Expr.Tuple Contents, Erlang.Pattern.Variable Result);

        private static EnvelopeColumn? ReadEnvelopeColumn(
            Expr body,
            Erlang.Pattern.Variable input,
            Expr.Match? materialized = null
        )
        {
            if (body is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable output, Value: Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Literal key, Expr.List { Items: [var field], Tail: null }] }],
                        Tail: Expr.Variable source
                    }
                } || source.Name != input.Name || !DistinctBindings(input, output))
            {
                return null;
            }
            if (materialized is not null)
            {
                if (materialized is not { Pattern: Erlang.Pattern.Variable local, Value: Expr.Tuple tuple }
                    || field is not Expr.Variable used || used.Name != local.Name || !DistinctBindings(input, local, output))
                {
                    return null;
                }
                field = tuple;
            }

            return field is Expr.Tuple value ? new(key.Value, value, output) : null;
        }

        private void EmitEnvelopeColumn(
            EnvelopeColumn plan,
            int slot,
            int scratch,
            int destination,
            Action<Expr> value
        )
        {
            owner.EmitTupleHeader(XRegisterTag, plan.Contents.Items.Count, scratch);
            foreach (var item in plan.Contents.Items)
            {
                if (item is Expr.Literal literal)
                {
                    owner.LiteralOperand(literal.Value);
                }
                else
                {
                    value(item);
                }
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, scratch), null, scratch);
            owner.EmitTupleHeader(XRegisterTag, 2, scratch);
            owner.LiteralOperand(plan.Key);
            owner.Operand(XRegisterTag, scratch);
            owner.Op(PutList, XRegisterTag, scratch);
            owner.Operand(YRegisterTag, slot);
            owner.Operand(XRegisterTag, destination);
        }

        private sealed record FinalizedSelection(Expr.Match Match, Expr.Call Final, Term Expected);

        private FinalizedSelection? ReadSelectionFinal(Expr item, Erlang.Pattern.Variable resource) =>
            item is Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call final } match
                && MatchesVariables(final.Arguments, resource) && TryResolveOrdinaryCallTarget(final, out _)
                ? new(match, final, expected.Value) : null;

        private sealed record SelectedStart(
            Atom Tag,
            ColumnListCall Log,
            EnvelopeColumn Envelope,
            Expr.Call Start,
            FinalizedSelection Close
        );

        private sealed record SelectedSpawn(
            ColumnListCall Empty,
            Term Default,
            Expr.Call Compute,
            long Minimum,
            Integer Limit,
            Expr.Call Convert,
            Erlang.Pattern.Variable Computed,
            DefaultSelection Option,
            Erlang.Pattern.Variable Parent,
            Expr.Fun Closure,
            Expr.Call Spawn,
            SelectedStart Selected
        );

        private SelectedSpawn? ReadSelectedSpawn(
            Clause row,
            Erlang.Pattern.Variable initial,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable saved
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable data]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output, Value: Expr.Case
                            {
                                Value: Expr.Call compute, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer limit }], Body: Expr.Sequence
                                    {
                                        Items: [var notify, var fallback]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable computed], Body: Expr.Sequence
                                    {
                                        Items: [
                                var effect, Expr.Match { Pattern: Erlang.Pattern.Variable server, Value: var choice },
                                var setup, Expr.Call
                                        {
                                            Arguments: [
                                    Expr.Variable first, Expr.Literal kind, Expr.Literal, Expr.Variable amount, Expr.Variable arg,
                                    Expr.Variable options, Expr.Variable handle, var tail]
                                        } start]
                                    }
                                }]
                            }
                        },
                        var release, Expr.Variable same]
                    }
                }
                || !MatchesVariables(compute.Arguments, data) || ReadDeltaFloor(compute) is not long minimum
                || ReadColumnList(notify, 1, 0) is not { } empty || !AttributeLiteral.TryNormalizeConstant(fallback, out var constant)
                || ReadColumnList(effect, 1, 1) is not { Values: [Expr.Call convert] } log
                || !MatchesVariables(convert.Arguments, computed) || !TryResolveOrdinaryCallTarget(convert, out _)
                || ReadDefaultSelection(
                    choice,
                    input,
                    initial,
                    saved,
                    data,
                    computed
                ) is not
                {
                    Hit: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable parent, Value: Expr.Call self },
                    Expr.Call
                        {
                            Function: AutoImportNames.Spawn, Arguments: [Expr.Fun
                            {
                                SelfName: null, Clauses: [
                                    { Patterns: [], Guard: null, Body: Expr.Sequence { Items: [Expr.Call { Arguments: [] }, Expr.Call consumer] } }]
                            } closure]
                        } spawn]
                    }
                } select
                || !IsReceiverSelf(self) || !owner.ResolvesErlangBif(spawn)
                || !MatchesVariables(
                    consumer.Arguments,
                    parent,
                    computed,
                    select.Value
                )
                || !DistinctBindings(
                    initial,
                    input,
                    saved,
                    data,
                    computed,
                    parent,
                    select.Value
                )
                || ReadEnvelopeColumn(setup, input) is not
                {
                    Contents.Items: [
                    Expr.Literal, Expr.Variable payload, Expr.Variable copied, Expr.Literal]
                } envelope
                || !DistinctBindings(
                    initial,
                    input,
                    saved,
                    data,
                    computed,
                    server,
                    envelope.Result,
                    output
                )
                || payload.Name != computed.Name || copied.Name != data.Name || same.Name != output.Name
                || first.Name != initial.Name || !kind.Value.Equals(tag) || amount.Name != computed.Name || arg.Name != data.Name
                || options.Name != envelope.Result.Name || handle.Name != server.Name || !AttributeLiteral.TryNormalizeConstant(tail, out var end)
                || end is not Nil || !TryResolveOrdinaryCallTarget(start, out _) || ReadSelectionFinal(release, saved) is not { } final)
            {
                return null;
            }

            return new(
                empty,
                constant,
                compute,
                minimum,
                limit,
                convert,
                computed,
                select,
                parent,
                closure,
                spawn,
                new(
                    tag,
                    log,
                    envelope,
                    start,
                    final
                )
            );
        }

        private SelectedStart? ReadSelectedStart(
            Clause row,
            Erlang.Pattern.Variable initial,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable saved
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable data]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [var effect, var setup, Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable first, Expr.Literal kind, Expr.Literal, Expr.Variable amount, Expr.Literal,
                            Expr.Variable options, Expr.Literal, var tail]
                            } start
                        }, var release, Expr.Variable same]
                    }
                }
                || ReadColumnList(effect, 1, 1) is not { } log || !MatchesVariables(log.Values, data)
                || ReadEnvelopeColumn(setup, input) is not { Contents.Items: [Expr.Literal, Expr.Literal, Expr.Variable copied] } envelope
                || !DistinctBindings(
                    initial,
                    input,
                    saved,
                    data,
                    output,
                    envelope.Result
                ) || same.Name != output.Name
                || copied.Name != data.Name || first.Name != initial.Name || !kind.Value.Equals(tag) || amount.Name != data.Name
                || options.Name != envelope.Result.Name || !AttributeLiteral.TryNormalizeConstant(tail, out var end)
                || end is not Nil || !TryResolveOrdinaryCallTarget(start, out _) || ReadSelectionFinal(release, saved) is not { } final)
            {
                return null;
            }

            return new(
                tag,
                log,
                envelope,
                start,
                final
            );
        }

        private sealed record SearchSelection(
            Expr.Match Acquisition,
            Atom Required,
            Expr.Call Prepare,
            Expr.Call Search,
            Term Default,
            ColumnListCall Error,
            FinalizedSelection Close,
            SelectedStart Direct,
            SelectedSpawn Dynamic,
            Integer Floor
        );

        private SearchSelection? ReadSearchSelection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable initial, Erlang.Pattern.Variable input],
                    Guard: Expr.Call { Function: AutoImportNames.IsList } guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom required },
                                Erlang.Pattern.Variable saved]
                            }, Value: Expr.Call { Arguments: [] } prepare
                        } acquisition,
                            Expr.Case
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false } search, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missed }], Body: Expr.Literal empty },
                            {
                                Guard: null, Patterns: [AliasPattern
                                {
                                    Left: Erlang.Pattern.Variable error, Right: Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom failed }, var skip]
                                    }
                                }],
                                Body: Expr.Sequence { Items: [var notify, var release, Expr.Variable same] }
                            },
                                var direct, var dynamicRow]
                        }]
                    }
                }]
                || !owner.ResolvesErlangBif(guard) || !MatchesVariables(guard.Arguments, input) || !IsWildcard(skip)
                || !DistinctBindings(
                    initial,
                    input,
                    saved,
                    error
                ) || !MatchesVariables(search.Arguments, input) || same.Name != error.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _) || ReadColumnList(notify, 1, 1) is not { } log
                || !MatchesVariables(log.Values, error) || ReadSelectionFinal(release, saved) is not { } final
                || ReadSelectedStart(
                    direct,
                    initial,
                    input,
                    saved
                ) is not { } first
                || ReadSelectedSpawn(
                    dynamicRow,
                    initial,
                    input,
                    saved
                ) is not { } second
                || new[] { failed, first.Tag, second.Selected.Tag }.Distinct().Count() != 3 || CompareAtoms(first.Tag, second.Selected.Tag) >= 0
                || !localFunctions.TryGetValue((search.Function, 1), out var producer) || ReadSearchContract(producer) is not { } shape
                || !shape.Empty.Value.Equals(missed) || !shape.Number.Success.Equals(first.Tag) || !shape.Number.Outer.Equals(failed)
                || shape.Plans.Any(p => !p.Outer.Equals(failed) || !p.Success.Equals(second.Selected.Tag)))
            {
                return null;
            }

            return new(
                acquisition,
                required,
                prepare,
                search,
                empty.Value,
                log,
                final,
                first,
                second,
                shape.Number.Floor
            );
        }

        private void EmitSelectedClosure(SelectedSpawn plan)
        {
            var saved = variables;
            var order = entryCaptureOrder;
            try
            {
                variables = new(StringComparer.Ordinal) { [plan.Computed.Name] = 1 };
                entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    [plan.Computed.Name] = 0,
                    [plan.Option.Value.Name] = 1,
                    [plan.Parent.Name] = 2
                };
                owner.EmitClosureAllocation(entryCaptureOrder.Count, 1, 1);
                EmitReceiverSelf(1);
                EmitGeneralClosure(
                    plan.Closure,
                    heapChecked: true,
                    captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        [plan.Option.Value.Name] = 0,
                        [plan.Parent.Name] = 1
                    }
                );
            }
            finally
            {
                variables = saved;
                entryCaptureOrder = order;
            }
        }

        private void EmitSelectionFinal(
            FinalizedSelection final,
            BeamSourceLocation at,
            int failure,
            bool trimmed = false
        )
        {
            ReloadOutgoingY(trimmed ? 0 : 2, 0);
            if (trimmed)
            {
                EmitRangeTrim(1, 1);
            }
            else
            {
                owner.EmitSlotKills([2]);
            }
            EmitBranchCall(final.Final, at);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(final.Expected);
        }

        private BeamSourceLocation EmitSelectedStart(SelectedStart plan, bool spawned, BeamSourceLocation at)
        {
            var args = plan.Start.Arguments;
            int scratch = spawned ? 1 : 0;
            EmitOwnedRecordHeap(plan.Envelope.Contents.Items.Count + 4 + 2 * ConsHeapWords, scratch);
            int slot = scratch;
            EmitEnvelopeColumn(
                plan.Envelope,
                3,
                scratch,
                5,
                _ => owner.Operand(YRegisterTag, slot--)
            );
            if (spawned)
            {
                ReloadOutgoingY(0, 4);
                ReloadOutgoingY(1, 3);
            }
            else
            {
                ReloadOutgoingY(0, 3);
                owner.EmitConstant(((Expr.Literal)args[4]).Value, 4);
            }
            owner.EmitConstant(((Expr.Literal)args[2]).Value, 2);
            if (spawned)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    6
                );
            }
            else
            {
                owner.EmitConstant(((Expr.Literal)args[6]).Value, 6);
            }
            owner.EmitConstant(plan.Tag, 1);
            owner.EmitConstant(Nil.Value, 7);
            ReloadOutgoingY(4, 0);
            owner.EmitSlotKills(spawned ? [0, 1, 3, 4] : [0, 3, 4]);
            at = EmitBranchCall(plan.Start, at);
            SaveOutgoingX(0, 4);

            return at;
        }

        private void EmitSelectionSpawn(
            SelectedSpawn plan,
            int failure,
            int finish,
            BeamSourceLocation at
        )
        {
            int active = Label();
            int join = owner.nextLabel + 3;
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(plan.Compute, at);
            SaveOutgoingX(0, 1);
            owner.Op(ExactEqualTest, LabelTag, active);
            owner.EmitTypedRegister(0, NumberTypeBits, lower: plan.Minimum);
            owner.LiteralOperand(plan.Limit);
            owner.EmitConstant(Nil.Value, 1);
            owner.EmitSlotKills([0, 1, 3, 4]);
            owner.EmitConstant(plan.Empty.Prefix[0], 0);
            EmitBranchCall(plan.Empty.Call, at);
            owner.EmitConstant(plan.Default, 4, YRegisterTag);
            JumpTo(join);
            Mark(active);
            at = EmitBranchCall(plan.Convert, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitColumnList(plan.Selected.Log, (XRegisterTag, 0));
            at = EmitBranchCall(plan.Selected.Log.Call, at);
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(((Expr.Literal)plan.Option.Call.Arguments[0]).Value, 0);
            at = EmitBranchCall(plan.Option.Call, at);
            EmitDefaultSelection(
                plan.Option,
                0,
                owner.nextLabel + 1,
                owner.nextLabel + 2
            );
            EmitSelectedClosure(plan);
            EmitBranchCall(plan.Spawn with { Module = ErlangModuleNames.Module }, at);
            Mark(Label());
            at = EmitSelectedStart(plan.Selected, true, at);
            Mark(Label());
            EmitSelectionFinal(plan.Selected.Close, at, failure);
            JumpTo(finish);
        }

        private void EmitSavedTupleField(
            int sourceTag,
            int source,
            int position,
            int slot
        )
        {
            owner.Op(GetTupleElement, sourceTag, source);
            owner.Operand(BeamWire.UnsignedTag, position);
            owner.Operand(YRegisterTag, slot);
        }

        private bool TryEmitSearchSelection(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadSearchSelection(function) is not { } plan)
            {
                return false;
            }

            int spawned = Label();
            int direct = spawned + 6;
            int shared = direct + 1;
            int error = shared + 1;
            int absent = error + 1;
            int invalid = absent + 1;
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitBranchFrame(2, 3);
            var at = EmitBranchCall(plan.Prepare, location);
            SaveOutgoingX(0, 2);
            owner.EmitRecordTest(
                invalid + 3,
                XRegisterTag,
                0,
                plan.Required,
                2
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(plan.Search, at);
            SaveOutgoingX(0, 1);
            owner.Op(IsTuple, LabelTag, absent);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitSavedTupleField(
                YRegisterTag,
                2,
                1,
                2
            );
            owner.EmitTuplePart(0, 0, 0);
            EmitSavedTupleField(
                YRegisterTag,
                1,
                1,
                0
            );
            owner.EmitMembershipSelect(
                0,
                error,
                [(plan.Direct.Tag, direct), (plan.Dynamic.Selected.Tag, spawned)],
                AtomTypeBits
            );

            Mark(spawned);
            EmitSelectionSpawn(
                plan.Dynamic,
                invalid,
                shared,
                at
            );
            Mark(Label());
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            owner.EmitSlotKills([1]);
            owner.EmitConstant(plan.Direct.Log.Prefix[0], 0);
            var here = EmitBranchCall(plan.Direct.Log.Call, at);
            here = EmitSelectedStart(plan.Direct, false, here);
            EmitSelectionFinal(plan.Direct.Close, here, invalid + 1);
            Mark(Label());
            ReloadOutgoingY(4, 0);
            owner.EmitFrameReturn(5);

            Mark(Label());
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 2);
            owner.EmitConstant(plan.Error.Prefix[0], 0);
            here = EmitBranchCall(plan.Error.Call, at);
            EmitSelectionFinal(
                plan.Close,
                here,
                invalid + 2,
                trimmed: true
            );
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(Label());
            owner.EmitConstant(plan.Default, 0);
            owner.EmitFrameReturn(5);
            foreach (var bad in new[] { plan.Dynamic.Selected.Close.Match, plan.Direct.Close.Match, plan.Close.Match, plan.Acquisition })
            {
                EmitRowFailure(
                    Label(),
                    bad,
                    XRegisterTag,
                    0
                );
            }

            return true;
        }
    }
}
