using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadProjectedTailBranch(CursorFlow flow, NestedTailRow row, CursorBlock miss)
        {
            if (!owner.CoreMapCallsEnabled || row.Projections is not { } context || row.Source.Body is not Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable converted,
                        Value: Expr.Call { Arguments: [Expr.Variable raw] } convert
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable carried,
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Variable firstItem, Expr.Variable field, Expr.Variable shared, Expr.Variable value]
                        } merge
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable option,
                        Value: Expr.Call
                        {
                            Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                            Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable source, var fallback]
                        }
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable outcome,
                        Value: Expr.Case { Value: Expr.Call select } choice
                    },
                        Expr.Case { Value: Expr.Variable selected } result
                    ]
                }
                || !BindOnce(
                    row.Names,
                    converted,
                    carried,
                    option,
                    outcome
                )
                || converted.Name != value.Name || selected.Name != outcome.Name
                || !context.State.Fields.TryGetValue(source.Name, out int mapField)
                || !context.Event.Fields.TryGetValue(firstItem.Name, out int initialField)
                || !TryFoldSourceConstant(fallback, out var defaultValue)
                || !MatchesVariables(
                    select.Arguments,
                    carried,
                    option,
                    converted
                )
                || ReadProjectedTailChoice(choice, row.Names) is not
                {
                    Otherwise: Expr.Variable kept,
                    Continue: Expr.Call
                    {
                        Arguments: [Expr.Variable secondItem, Expr.Variable repeated, Expr.Variable old, Expr.Variable saved, ..]
                    } check
                } first || first.Alternative.Alias?.Name != kept.Name
                || !context.Event.Fields.TryGetValue(secondItem.Name, out int finalField)
                || repeated.Name != shared.Name || old.Name != converted.Name || saved.Name != carried.Name
                || ReadProjectedTailChoice(result, row.Names) is not
                {
                    Otherwise: Expr.Call { Arguments: [Expr.Variable reason, var prefix, Expr.Variable receiver] } reject
                } last || last.Alternative.Alias?.Name != reason.Name || receiver.Name != context.State.Alias?.Name
                || ReadCheckedEventConstant(prefix) is not { } marker
                || ReadProjectedTailApply(
                    context,
                    last.Continue,
                    row.Names,
                    carried
                ) is not { } apply
                || !TryResolveOrdinaryCallTarget(convert, out var convertModule) || convertModule == ErlangModuleNames.Module
                || !TryResolveOrdinaryCallTarget(merge, out var mergeModule) || mergeModule == ErlangModuleNames.Module
                || !TryResolveOrdinaryCallTarget(select, out var selectModule) || selectModule == ErlangModuleNames.Module
                || !TryResolveOrdinaryCallTarget(check, out var checkModule) || checkModule == ErlangModuleNames.Module
                || !TryResolveOrdinaryCallTarget(reject, out var rejectModule) || rejectModule == ErlangModuleNames.Module
                || context.Children.FirstOrDefault(x => x.Record.Fields.ContainsKey(raw.Name)) is not { } immediate
                || !apply.First.Child.Record.Fields.TryGetValue(field.Name, out int localField)
                || !apply.First.Child.Record.Fields.TryGetValue(shared.Name, out int sharedField)
                || localField >= sharedField || firstItem.Name == secondItem.Name)
            {
                return null;
            }

            // The checked record updates and the dynamic receiver retain their roots until
            // the terminal apply. Other children can die at the first argument conversion.
            var retained = new[] { apply.Receiver, apply.First.Child, apply.Second.Child }
                .Distinct().OrderBy(child => child.Register).ToArray();
            const int choiceSlot = 0;
            const int carriedSlot = choiceSlot + 1;
            const int convertedSlot = carriedSlot + 1;
            const int sharedSlot = convertedSlot + 1;
            const int firstSaved = sharedSlot + 1;

            int Slot(ProjectedTailChild child) => firstSaved + Array.IndexOf(retained, child);
            int stateSlot = firstSaved + retained.Length;
            int eventSlot = stateSlot + 1;
            int frame = eventSlot + 1;
            var extra = new List<(int Slot, int Field, int Destination)>();
            for (int i = 4; i < check.Arguments.Count; i++)
            {
                if (check.Arguments[i] is not Expr.Variable argument
                    || retained.FirstOrDefault(child => child.Record.Fields.ContainsKey(argument.Name)) is not { } root)
                {
                    return null;
                }

                extra.Add((Slot(root), root.Record.Fields[argument.Name], i));
            }

            var firstError = new CursorBlock(() => EmitCaseEnd(CaseSourceLocation(choice))) { Incoming = true };
            var lastError = new CursorBlock(() => EmitCaseEnd(CaseSourceLocation(result))) { Incoming = true };
            var invalidMap = new CursorBlock(() => EmitIndexedBadMap(1, frame, default)) { Incoming = true };
            var missing = new CursorBlock(() => owner.EmitConstant(defaultValue, 1)) { Incoming = true };
            var success = new CursorBlock(() =>
            {
                owner.EmitAtomTest(0, last.Success.Name, lastError.Label);
                int heap = context.State.Count + apply.First.Child.Record.Count + apply.Second.Child.Record.Count + 3;
                EmitOwnedRecordHeap(heap, 0);
                EmitOwnedRecordUpdate(
                    apply.First.Child.Record.Count,
                    YRegisterTag,
                    Slot(apply.First.Child),
                    0,
                    [(apply.First.Index, 0, 0, apply.First.Value)]
                );
                EmitStackRecordUpdateTo(
                    apply.Second.Child.Record.Count,
                    Slot(apply.Second.Child),
                    1,
                    true,
                    (apply.Second.Index, YRegisterTag, carriedSlot, 0)
                );
                EmitStackRecordUpdateTo(
                    context.State.Count,
                    stateSlot,
                    2,
                    false,
                    (apply.First.Child.Position, XRegisterTag, 0, TupleTypeBits),
                    (apply.Second.Child.Position, XRegisterTag, 1, TupleTypeBits)
                );
                EmitSavedRecordField(Slot(apply.Receiver), apply.MethodField, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                owner.EmitConstant(apply.SecondValue, 1);
                owner.EmitConstant(apply.Method, 4);
                owner.EmitConstant(apply.FirstValue, 0);
                EmitPreparedApply(
                    apply.Apply,
                    3,
                    frame,
                    owner.lastEmittedLine
                );
            })
            {
                Incoming = true
            };
            var joined = new CursorBlock(() =>
            {
                EmitProjectionTest(IsTuple, 0, success.Label);
                EmitDetailRecordTest(
                    0,
                    last.Alternative.Count,
                    last.Alternative.Tag,
                    lastError.Label,
                    TupleTypeBits
                );
                ReloadOutgoingY(stateSlot, 2);
                owner.EmitConstant(marker, 1);
                EmitProtectedProjectionTail(reject with
                {
                    Module = rejectModule
                }, frame, owner.lastEmittedLine);
            })
            {
                Incoming = true
            };
            var verify = new CursorBlock(() =>
            {
                owner.EmitAtomTest(0, first.Success.Name, firstError.Label);
                foreach (var part in extra)
                {
                    EmitSavedRecordField(part.Slot, part.Field, part.Destination);
                }

                EmitSavedRecordField(eventSlot, finalField, 0);
                ReloadOutgoingY(carriedSlot, 3);
                ReloadOutgoingY(convertedSlot, 2);
                ReloadOutgoingY(sharedSlot, 1);
                ClearDetailSlots(
                    choiceSlot,
                    convertedSlot,
                    sharedSlot,
                    eventSlot
                );
                EmitBranchCall(check with
                {
                    Module = checkModule
                }, owner.lastEmittedLine);
            })
            {
                Incoming = true
            };
            var decide = new CursorBlock(() =>
            {
                ReloadOutgoingY(convertedSlot, 2);
                EmitBranchCall(select with
                {
                    Module = selectModule
                }, owner.lastEmittedLine);
                SaveOutgoingX(0, choiceSlot);
                EmitProjectionTest(IsTuple, 0, verify.Label);
                EmitDetailRecordTest(
                    0,
                    first.Alternative.Count,
                    first.Alternative.Tag,
                    firstError.Label,
                    TupleTypeBits
                );
                ReloadOutgoingY(choiceSlot, 0);
                JumpTo(joined.Label);
            })
            {
                Incoming = true
            };

            flow.Place(missing);
            flow.Place(decide);
            flow.Place(verify);
            flow.Place(joined);
            flow.Place(success);
            flow.Place(invalidMap);
            flow.Fail(lastError);
            flow.Fail(firstError);

            return () =>
            {
                EmitDetailRecordTest(
                    2,
                    context.State.Count,
                    context.State.Tag,
                    miss.Label
                );
                foreach (var part in context.Children)
                {
                    owner.EmitTuplePart(2, part.Position, part.Register);
                    EmitDetailRecordTest(
                        part.Register,
                        part.Record.Count,
                        part.Record.Tag,
                        miss.Label
                    );
                    foreach (var (position, expected) in part.Tests)
                    {
                        owner.EmitTuplePart(part.Register, position, part.Register + 1);
                        owner.Op(ExactEqualTest, LabelTag, miss.Label);
                        owner.Operand(XRegisterTag, part.Register + 1);
                        owner.LiteralOperand(expected);
                    }
                }

                int live = retained.Append(immediate).Max(child => child.Register) + 1;
                EmitFrameAllocation(live, frame);
                EmitFrameInitialization(0, firstSaved);
                foreach (var child in retained)
                {
                    SaveOutgoingX(child.Register, Slot(child));
                }

                SaveOutgoingX(2, stateSlot);
                SaveOutgoingX(1, eventSlot);
                owner.EmitTuplePart(immediate.Register, immediate.Record.Fields[raw.Name], 0);
                var at = EmitBranchCall(convert with
                {
                    Module = convertModule
                }, owner.lastEmittedLine);
                EmitSavedRecordField(Slot(apply.First.Child), localField, 1);
                EmitSavedProductField(Slot(apply.First.Child), sharedField, sharedSlot);
                EmitSavedRecordField(eventSlot, initialField, 2);
                SaveOutgoingX(0, convertedSlot);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                ReloadOutgoingY(sharedSlot, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitBranchCall(merge with
                {
                    Module = mergeModule
                }, at);
                EmitSavedRecordField(stateSlot, mapField, 1);
                SaveOutgoingX(0, carriedSlot);
                EmitMapTypeTest(1, invalidMap.Label);
                EmitKnownMapFields(
                    XRegisterTag,
                    1,
                    missing.Label,
                    (key, XRegisterTag, 1)
                );
                JumpTo(decide.Label);
            };
        }
    }
}
