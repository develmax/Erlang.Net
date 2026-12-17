using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RowFieldEffect(Expr.Call Call, Term Template, Expr.Call? Extra);

        private RowFieldEffect? ReadRowFieldEffect(Expr expression, string target, string field)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Variable receiver, var template, Expr.List { Items: [Expr.Variable first, ..], Tail: null } arguments]
                } call || receiver.Name != target || first.Name != field || !TryFoldSourceConstant(template, out var constant)
                || !TryResolveOrdinaryCallTarget(call, out _))
                return null;

            if (arguments.Items.Count == 1)
                return new(call, constant, null);

            return arguments.Items is [_, Expr.Call { Arguments.Count: 0 } extra] && TryResolveOrdinaryCallTarget(extra, out _)
                ? new(call, constant, extra) : null;
        }

        // A tuple catch-all subsumes earlier tagged rows at the same arity.
        // Split off the independent cons arm, project once, and schedule fields
        // in last-use order. Only the surviving receiver crosses every call.
        private bool TryEmitTupleDocument(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable simple, var firstPattern],
                    Body: Expr.Call { Arguments: [Expr.Variable receiver, Expr.Call convert] } write
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable tagged, var secondPattern],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call project },
                            Expr.Call
                        {
                            Arguments: [Expr.Variable target,
                                Expr.Call { Arguments: [var separator, Expr.Variable joined] } join]
                        } finish]
                    } record
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable stream, Erlang.Pattern.Tuple tuple],
                    Body: Expr.Sequence
                    {
                        Items: [..,
                            Expr.Call
                        {
                            Arguments: [Expr.Fun visit,
                                Expr.Call { Arguments: [Expr.Call expand] } rearrange]
                        } traverse,
                            var after,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable table,
                            Value: Expr.Call { Arguments: [Expr.Fun combine, var seed, Expr.Variable source] } fold
                        },
                            Expr.Call { Arguments: [Expr.Fun consume, Expr.Variable input] } emit]
                    } generic
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable listTarget, AliasPattern alias],
                    Body: Expr.Call { Arguments: [Expr.Fun action, Expr.Variable list] } each
                }]
                || ReadEventRecord(firstPattern) is not { Alias: { } whole, Fields.Count: 0 } first
                || !DistinctBindings(whole, simple) || simple.Name != receiver.Name || !MatchesVariables(convert.Arguments, whole)
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(write, out _)
                || ReadEventRecord(secondPattern) is not { Alias: null } second || second.Tag.Equals(first.Tag)
                || first.Count != second.Count || tuple.Items.Count != first.Count
                || record.Items.Count < 4 || second.Fields.Count != record.Items.Count - 1
                || !DistinctBindings(result, tagged) || second.Fields.ContainsKey(result.Name) || second.Fields.ContainsKey(tagged.Name)
                || tagged.Name != target.Name || result.Name != joined.Name || !TryFoldSourceConstant(separator, out var split)
                || project.Arguments is not [Expr.Variable last] || !second.Fields.ContainsKey(last.Name)
                || !TryResolveOrdinaryCallTarget(project, out _) || !TryResolveOrdinaryCallTarget(join, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _)
                || !TryReadPatternAlias(alias, out var rows, out var shape)
                || shape is not Erlang.Pattern.List { Items: [var h], Tail: Erlang.Pattern.Variable t }
                || !IsWildcard(h) || !IsWildcard(t) || !DistinctBindings(listTarget, rows) || list.Name != rows.Name
                || !TryResolveOrdinaryCallTarget(each, out _) || !HasClosureInputs(action, [listTarget, rows], listTarget)
                || generic.Items.Count != tuple.Items.Count + 1 || tuple.Items.Count < 5
                || tuple.Items.Count + 2 >= FirstReservedXRegister || !IndependentVariables(tuple.Items, stream, table))
                return false;

            var fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            Erlang.Pattern.Variable[] bindings = [stream, .. fields];
            if (!DistinctBindings([.. bindings, table]) || !MatchesVariables(expand.Arguments, fields[^3])
                || fields[^2].Name != source.Name || source.Name != input.Name
                || !TryFoldSourceConstant(seed, out var initial)
                || !HasClosureInputs(visit, bindings, stream) || !HasClosureInputs(combine, bindings)
                || !HasClosureInputs(
                    consume,
                    [.. bindings, table],
                    stream,
                    table
                )
                || !TryResolveOrdinaryCallTarget(traverse, out _) || !TryResolveOrdinaryCallTarget(rearrange, out _)
                || !TryResolveOrdinaryCallTarget(expand, out _) || !TryResolveOrdinaryCallTarget(fold, out _)
                || !TryResolveOrdinaryCallTarget(emit, out _) || ReadRowFieldEffect(after, stream.Name, fields[^1].Name)
                    is not { Extra: null } suffix)
                return false;

            var projections = second.Fields.OrderBy(pair => pair.Value).ToArray();
            if (projections[^1].Key != last.Name)
                return false;

            var projected = new List<RowFieldEffect>();
            for (int i = 0; i < projections.Length - 1; i++)
            {
                if (ReadRowFieldEffect(record.Items[i], tagged.Name, projections[i].Key) is not { Extra: null } step)
                    return false;

                projected.Add(step);
            }

            var prefix = new List<RowFieldEffect>();
            for (int i = 0; i < fields.Length - 3; i++)
            {
                if (ReadRowFieldEffect(generic.Items[i], stream.Name, fields[i].Name) is not { } step
                    || (step.Extra is not null) != (i == 0))
                    return false;

                prefix.Add(step);
            }

            var saved = variables;
            var previous = entryCaptureOrder;
            try
            {
                variables = new Dictionary<string, int>();
                entryCaptureOrder = null;
                int tuples = Label();
                int wholeRow = Label();
                int projectedRow = Label();
                int defaultRow = Label();
                owner.EmitNonemptyList(1, tuples);
                owner.EmitClosureAllocation(1, 2, 1);
                EmitGeneralClosure(action, heapChecked: true, captureRegisters: new Dictionary<string, int> { [listTarget.Name] = 0 });
                EmitPreparedTail(each, location);

                Mark(tuples);
                EmitTupleArityGuard(1, fields.Length, failure);
                for (int i = 0; i < fields.Length; i++)
                    owner.EmitTuplePart(1, i, i + 2);

                EmitLiteralBranches(
                    2,
                    defaultRow,
                    (first.Tag, wholeRow),
                    (second.Tag, projectedRow)
                );
                Mark(wholeRow);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(0, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                var at = EmitBranchCall(convert, location);
                EmitReceiverTail(write, at);

                Mark(projectedRow);
                int slots = projections.Length;
                EmitFrameAllocation(projections[^1].Value + 3, slots, ConsHeapWords);
                for (int i = 1; i < projections.Length; i++)
                    SaveOutgoingX(2 + projections[i].Value, i - 1);

                SaveOutgoingX(0, slots - 1);
                at = location;
                for (int i = 0; i < projected.Count; i++)
                {
                    if (i > 0)
                        EmitOwnedRecordHeap(ConsHeapWords, 0);

                    EmitFormatCons(
                        i == 0 ? XRegisterTag : YRegisterTag,
                        i == 0 ? 2 + projections[0].Value : 0,
                        null,
                        0,
                        2
                    );
                    owner.EmitConstant(projected[i].Template, 1);
                    if (i > 0)
                    {
                        EmitRangeTrim(1, --slots);
                        ReloadOutgoingY(slots - 1, 0);
                    }

                    at = EmitBranchCall(projected[i].Call, at);
                }

                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                at = EmitBranchCall(project, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(split, 0);
                at = EmitBranchCall(join, at);
                EmitReceiverTail(finish, at);

                Mark(defaultRow);
                slots = fields.Length + 1;
                EmitFrameAllocation(fields.Length + 2, slots);
                for (int i = 0; i < fields.Length; i++)
                    SaveOutgoingX(i + 2, i);

                SaveOutgoingX(0, slots - 1);
                at = location;
                foreach (var step in prefix)
                {
                    if (step.Extra is { } extra)
                    {
                        at = EmitBranchCall(extra, at);
                        EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                        EmitFormatCons(
                            XRegisterTag,
                            0,
                            null,
                            0,
                            0
                        );
                    }
                    else
                        EmitOwnedRecordHeap(ConsHeapWords, 0);

                    EmitFormatCons(
                        YRegisterTag,
                        0,
                        step.Extra is null ? null : XRegisterTag,
                        0,
                        2
                    );
                    owner.EmitConstant(step.Template, 1);
                    if (slots > 5)
                        EmitRangeTrim(1, --slots);
                    else
                        EmitFrameInitialization(0, 1);

                    ReloadOutgoingY(slots - 1, 0);
                    at = EmitBranchCall(step.Call, at);
                }

                owner.EmitClosureAllocation(1, 0, 1);
                variables[stream.Name] = slots - 1;
                EmitGeneralClosure(visit, heapChecked: true, destinationTag: YRegisterTag);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, --slots);
                at = EmitBranchCall(expand, at);
                at = EmitBranchCall(rearrange, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, --slots);
                at = EmitBranchCall(traverse, at);
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                EmitFormatCons(
                    YRegisterTag,
                    1,
                    null,
                    0,
                    2
                );
                owner.EmitConstant(suffix.Template, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, --slots);
                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(suffix.Call, at);

                owner.EmitClosureAllocation(0, 0, 1);
                variables.Clear();
                EmitGeneralClosure(combine, heapChecked: true);
                ReloadOutgoingY(0, 2);
                owner.EmitConstant(initial, 1);
                at = EmitBranchCall(fold, at);
                owner.EmitClosureAllocation(2, 1, 1);
                variables[stream.Name] = 1;
                entryCaptureOrder = new Dictionary<string, int> { [stream.Name] = 0, [table.Name] = 1 };
                EmitGeneralClosure(consume, heapChecked: true, x0Capture: table.Name);
                ReloadOutgoingY(0, 1);
                EmitProtectedProjectionTail(emit, slots, at);

                return true;
            }
            finally
            {
                variables = saved;
                entryCaptureOrder = previous;
            }

            void EmitReceiverTail(Expr.Call tail, BeamSourceLocation at)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(tail, 1, at);
            }
        }
    }
}
