using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoundMapActions(
            Erlang.Pattern.Variable Traverse,
            Expr.Fun Traversal,
            Expr.Call ReadList,
            Expr.Call Reverse,
            Expr.Call Report,
            ComprehensionQualifier.Generator Generator,
            Erlang.Pattern.Variable Count,
            Expr.Fun Counter,
            Expr.Call ReadValue,
            Expr.Call Length
        );

        private bool ReadsMapGet(Expr.Call call) =>
            call is { DynamicRemote: false, Module: MapModuleNames.Module, Function: MapModuleNames.Get }
                || call.Function == ErlangModuleNames.MapGet && owner.ResolvesErlangBif(call);

        private BoundMapActions? ReadBoundActions(
            EventMapRow row,
            Expr first,
            Expr second,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable source
        )
        {
            if (first is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable traverse, Value: Expr.Fun
                    {
                        SelfName: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable map],
                                Body: Expr.Sequence
                                {
                                    Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable list, Value: Expr.Call lookup },
                            Expr.ListComprehension
                                    {
                                        Items: [Expr.Block { Body: Expr.Call output }],
                                        Qualifiers: [ComprehensionQualifier.Generator
                                        {
                                            Strict: false, Pattern: Erlang.Pattern.Variable item,
                                            Source: Expr.Call
                                            {
                                                Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                                                DynamicRemote: false
                                            } reverse
                                        } generator]
                                    }]
                                }
                            }]
                    } closure
                }
                || second is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable count, Value: Expr.Fun
                    {
                        SelfName: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable index],
                                Body: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Call read] } length
                            }]
                    } counter
                }
                || !row.Fresh(traverse, count) || !DistinctBindings(
                    key,
                    map,
                    list,
                    item,
                    context
                )
                || !DistinctBindings(index, source) || !ReadsMapGet(lookup) || !MatchesVariables(lookup.Arguments, key, map)
                || !MatchesVariables(reverse.Arguments, list) || !MatchesVariables(
                    output.Arguments,
                    context,
                    key,
                    item
                )
                || !TryResolveOrdinaryCallTarget(output, out _) || !ReadsMapGet(read) || !MatchesVariables(read.Arguments, index, source)
                || !owner.ResolvesErlangBif(length))
            {
                return null;
            }

            return new(
                traverse,
                closure,
                lookup,
                reverse,
                output,
                generator,
                count,
                counter,
                read,
                length
            );
        }

        private void EmitDirectMapApply(Expr.Apply apply, List<int> references, ref BeamSourceLocation at)
        {
            owner.EmitConstant(((Expr.Literal)apply.Arguments[0]).Value, 0);
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.Op(LocalCall, BeamWire.UnsignedTag, apply.Arguments.Count + 1);
            references.Add(checked((int)owner.instructions.Position));
            owner.Operand(LabelTag, 0);
        }

        private void PlanDirectMapBodies(
            FunctionDefinition parent,
            BoundMapActions plan,
            List<int> walk,
            List<int> count
        )
        {
            int boundary = owner.closures.Count;
            if (!owner.directLambdaBodies.TryGetValue(boundary, out var bodies))
            {
                bodies = [];
                owner.directLambdaBodies.Add(boundary, bodies);
            }

            // The list generator consumes one Core ordinal before its containing fun.
            var counter = AnonymousClosureName(parent, 2);
            var traversal = AnonymousClosureName(parent, 1);
            var loop = MappingName(parent.Name, parent.Arity);
            var calls = new List<int>();
            var source = location;

            BeamSourceLocation Declaration(Expr.Fun lambda) =>
                lambda.DeclarationLine == 0 ? source : new(lambda.DeclarationFile, lambda.DeclarationLine);

            int Start(
                string name,
                int arity,
                BeamSourceLocation header,
                List<int> references
            )
            {
                owner.StartFunction(
                    name,
                    arity,
                    header,
                    exported: false
                );
                int entry = owner.nextLabel - 1;
                foreach (int position in references)
                {
                    owner.deferredLabelOperands.Add((position, entry));
                }

                return entry;
            }

            void Lookup(Expr.Call call, int register, ref BeamSourceLocation previous)
            {
                owner.EmitArithmeticLine(call.SourceLine, ref previous);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, register);
            }

            bodies.Add(() =>
            {
                var at = Declaration(plan.Traversal);
                at = new(
                    plan.Generator.GeneratorFile ?? at.File,
                    plan.Generator.GeneratorLine > 0 ? plan.Generator.GeneratorLine : plan.Reverse.SourceLine
                );
                int entry = Start(
                    loop,
                    3,
                    at,
                    calls
                );
                int done = Label();
                owner.EmitNonemptyList(0, done);
                EmitFrameAllocation(3, 3);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    YRegisterTag,
                    0
                );
                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(plan.Report, at);
                ReloadOutgoingY(0, 3);
                ReloadOutgoingY(2, 1);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(1, 2);
                EmitRangeTrim(2, 1);
                owner.MoveToX0(XRegisterTag, 3);
                owner.EmitArithmeticLine(plan.Reverse.SourceLine, ref at);
                owner.Op(LocalCall, BeamWire.UnsignedTag, 3);
                owner.Operand(LabelTag, entry);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
                Mark(done);
                owner.instructions.WriteByte(Return);
            });
            bodies.Add(() =>
            {
                var at = Declaration(plan.Traversal);
                Start(
                    traversal,
                    3,
                    at,
                    walk
                );
                Lookup(plan.ReadList, 1, ref at);
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(plan.Reverse, at);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 3);
                calls.Add(checked((int)owner.instructions.Position));
                owner.Operand(LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
            });
            bodies.Add(() =>
            {
                var at = Declaration(plan.Counter);
                Start(
                    counter,
                    2,
                    at,
                    count
                );
                Lookup(plan.ReadValue, 0, ref at);
                EmitUnaryGc(plan.Length.Function, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            });
        }

        private Action? PlanBoundMapSummary(
            FunctionDefinition function,
            EventMapRow row,
            int miss,
            int failure
        )
        {
            if (row is not
                {
                    Guard: null, Data: Erlang.Pattern.Variable,
                    Fields: [{ Value: Erlang.Pattern.Variable baseMap }, { Value: Erlang.Pattern.Variable device },
                    { Value: Erlang.Pattern.Variable start }, { Value: Erlang.Pattern.Variable other }, var nested],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call prepare, var traverse, _, .., var count,
                        Expr.Call
                        {
                            Arguments: [Expr.Variable from, var format, Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.List { Tail: null, Items.Count: 4 } calls, Right: Expr.List
                                {
                                    Tail: null, Items: [
                                _, _, _, _, Expr.Call
                                    {
                                        Arguments: [Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus,
                                            Left: Expr.Call { Arguments: [] } current, Right: Expr.Variable began
                                        } elapsed]
                                    } convert]
                                } suffix
                            }]
                        } print,
                        Expr.Call after, Expr.Call { Arguments: [Expr.Variable context, Expr.Literal final] } finish, var returned]
                    } body
                }
                || !DistinctBindings(
                    baseMap,
                    device,
                    start,
                    other
                ) || ReadSplitColumns(nested.Value) is not { } pair
                || !MatchesVariables(prepare.Arguments, device) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || ReadBoundActions(
                    row,
                    traverse,
                    count,
                    device,
                    baseMap
                ) is not { } actions
                || !MatchesVariables(suffix.Items.Take(4).ToArray(), pair) || began.Name != start.Name
                || !TryResolveOrdinaryCallTarget(current, out _) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(print, out _) || !TryFoldSourceConstant(format, out var text) || from.Name != device.Name
                || !TryResolveOrdinaryCallTarget(after, out _) || !MatchesVariables(after.Arguments, device)
                || !TryResolveOrdinaryCallTarget(finish, out _) || context.Name != device.Name
                || ReadStateEventResult(returned, row.State) is not { } prefix)
            {
                return null;
            }

            var effects = body.Items.Skip(2).SkipLast(5).ToArray();
            var counts = new List<Expr.Apply>();
            int last = -1;
            for (int i = 0; i < effects.Length; ++i)
            {
                if (effects[i] is Expr.Call { Arguments: [Expr.Variable target, Expr.Literal] } effect
                    && target.Name == device.Name && TryResolveOrdinaryCallTarget(effect, out _))
                {
                    continue;
                }
                if (effects[i] is not Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Literal, Expr.Variable source] }
                    || callback.Name != actions.Traverse.Name || source.Name != baseMap.Name && source.Name != other.Name)
                {
                    return null;
                }
                if (source.Name == other.Name)
                {
                    last = i;
                }
            }
            foreach (var item in calls.Items)
            {
                if (item is not Expr.Apply { Function: Expr.Variable counter, Arguments: [Expr.Literal] } apply
                    || counter.Name != actions.Count.Name)
                {
                    return null;
                }
                counts.Add(apply);
            }
            if (last < 0 || entries.ContainsKey((MappingName(function.Name, function.Arity), 3))
                || entries.ContainsKey((AnonymousClosureName(function, 1), 3)) || entries.ContainsKey((AnonymousClosureName(function, 2), 2)))
            {
                return null;
            }

            return () =>
            {
                var walk = new List<int>();
                var sizes = new List<int>();
                PlanDirectMapBodies(
                    function,
                    actions,
                    walk,
                    sizes
                );
                EmitColumnRead(
                    row,
                    4,
                    miss,
                    failure
                );
                EmitSplitColumns(8, 9, miss);
                EmitFrameAllocation(10, 9);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(9, 2);
                for (int i = 4; i <= 8; ++i)
                {
                    SaveOutgoingX(i, i - 1);
                }
                SaveOutgoingX(1, 8);
                owner.MoveToX0(XRegisterTag, 5);
                var at = EmitBranchCall(prepare, location);
                for (int i = 0; i < effects.Length; ++i)
                {
                    if (effects[i] is Expr.Call call)
                    {
                        owner.EmitConstant(((Expr.Literal)call.Arguments[1]).Value, 1);
                        ReloadOutgoingY(4, 0);
                        at = EmitBranchCall(call, at);
                    }
                    else
                    {
                        var apply = (Expr.Apply)effects[i];
                        if (((Expr.Variable)apply.Arguments[1]).Name == baseMap.Name)
                        {
                            ReloadOutgoingY(3, 1);
                            ReloadOutgoingY(4, 2);
                        }
                        else
                        {
                            ReloadOutgoingY(4, 2);
                            ReloadOutgoingY(6, 1);
                            if (i == last)
                            {
                                owner.EmitSlotKills([6]);
                            }
                        }
                        EmitDirectMapApply(apply, walk, ref at);
                    }
                }
                int[] destinations = [6, 1, 3, 0];
                for (int i = 0; i < counts.Count; ++i)
                {
                    // Schedule the independent result spill first. On the
                    // final use the new value takes over the captured slot.
                    const int capturedSlot = 3;
                    if (i > 0 && destinations[i - 1] != capturedSlot)
                    {
                        SaveOutgoingX(0, destinations[i - 1]);
                    }

                    ReloadOutgoingY(capturedSlot, 1);
                    if (i > 0 && destinations[i - 1] == capturedSlot)
                    {
                        SaveOutgoingX(0, capturedSlot);
                    }

                    EmitDirectMapApply(counts[i], sizes, ref at);
                }
                SaveOutgoingX(0, destinations[^1]);
                at = EmitBranchCall(current, at);
                owner.EmitArithmeticLine(elapsed.SourceLine, ref at);
                EmitCheckedArithmetic(elapsed.Operator, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 5);
                owner.Operand(XRegisterTag, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    5
                );
                destinations[^1] = 5;
                EmitRangeTrim(1, 8);
                at = EmitBranchCall(convert, at);
                EmitOwnedRecordHeap(ConsHeapWords * (counts.Count + pair.Length + 1), 1);
                for (int i = 0; i < pair.Length; ++i)
                {
                    owner.EmitTuplePart(
                        i < 2 ? 1 : 6,
                        i % 2,
                        i + 1,
                        YRegisterTag
                    );
                }
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                foreach (int register in new[] { 2, 1, 4, 3 })
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, register), 0, 0);
                }
                for (int i = destinations.Length - 1; i >= 0; --i)
                {
                    EmitBranchCons(() => owner.Operand(YRegisterTag, destinations[i] - 1), 0, i == 0 ? 2 : 0);
                }
                owner.EmitConstant(text, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    3,
                    YRegisterTag,
                    6
                );
                EmitRangeTrim(6, 2);
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(print, at);
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(after, at);
                owner.EmitConstant(final.Value, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                EmitBranchCall(finish, at);
                EmitProjectedReturn(prefix, 1, 0);
            };
        }

        private bool TryEmitEventMapDispatch(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || !owner.CoreMapCallsEnabled || recursiveClosure is not null
                || function.Arity != 2 || function.Clauses.Count < 8)
            {
                return false;
            }

            var input = new List<EventMapRow>();
            foreach (var clause in function.Clauses)
            {
                if (ReadEventMapRow(clause) is not { } row || input.Count != 0 && !input[0].Record.Equals(row.Record))
                {
                    return false;
                }
                input.Add(row);
            }

            // Group adjacent concrete selectors before testing variable clauses.
            // Sharing is only sound for consecutive rows in the same type tree.
            var initial = input.TakeWhile(row => row.Selector is Erlang.Pattern.Literal).ToArray();
            var remaining = input.Skip(initial.Length).ToArray();
            var repeated = remaining.Skip(1).TakeWhile(row => row.Selector is Erlang.Pattern.Literal).ToArray();
            var tail = remaining.Skip(repeated.Length + 1).ToArray();
            int start = owner.nextLabel;
            int pairs = start + 1;
            int reduction = pairs + 6;
            int columns = reduction + 4;
            int guarded = columns + 7;
            int merged = guarded + 5;
            int fallback = merged + 1;
            if (initial is not [{ Selector: Erlang.Pattern.Literal { Value: Atom direct } }, { Selector: Erlang.Pattern.Literal { Value: Atom pair } }, ..]
                || CompareAtoms(pair, direct) >= 0 || initial.Skip(1).Any(row => !((Erlang.Pattern.Literal)row.Selector).Value.Equals(pair))
                || remaining.Length == 0 || tail is not [var one, var two, { Selector: Erlang.Pattern.Literal { Value: Atom shared } } summary, var other]
                || PlanSingleEventWrite(initial[0]) is not { } write
                || PlanProjectedPair(initial[1..], reduction, columns) is not { } select
                || PlanColumnDelta(remaining[0], columns, guarded) is not { } reduce
                || PlanColumnTuples(repeated, guarded) is not { } project
                || PlanGuardedTuplePair(
                    one,
                    two,
                    shared,
                    merged,
                    fallback
                ) is not { } split
                || PlanBoundMapSummary(
                    function,
                    summary,
                    fallback,
                    failure
                ) is not { } finish
                || PlanEventMapFallback(other, failure) is not { } rest)
            {
                return false;
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                input[0].Record,
                4
            );
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 3, 3);
            owner.EmitMembershipSelect(2, reduction, [(pair, pairs), (direct, start)]);
            foreach (var emit in new[] { write, select, reduce, project, split, finish, rest })
            {
                Mark(Label());
                emit();
            }

            return true;
        }
    }
}
