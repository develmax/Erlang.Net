using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FoldedRecordPlan(
            EventRecord Record,
            Expr.Call Fold,
            Expr.Fun Closure,
            Term Initial,
            Term Keys,
            Expr.Call Suffix,
            int Field,
            Term End,
            Expr.Call Consume
        );

        private FoldedRecordPlan? ReadFoldedRecord(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var shape], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable input, Value: var source },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output, Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.FoldLeft, DynamicRemote: false,
                                Arguments: [Expr.Fun { SelfName: null } closure, var seed, Expr.Variable keys]
                            } fold
                        },
                    Expr.Call
                        {
                            Arguments: [Expr.List
                            {
                                Items: [Expr.Variable result], Tail: Expr.Call
                                {
                                    Arguments: [Expr.Variable field, var initial]
                                } suffix
                            }]
                        } consume]
                    }
                }]
                || ReadEventRecord(shape) is not { Alias: { } bound } record
                || !record.Fields.TryGetValue(field.Name, out int column)
                || !DistinctBindings(input, output, bound) || record.Fields.ContainsKey(input.Name) || record.Fields.ContainsKey(output.Name)
                || keys.Name != input.Name || result.Name != output.Name || !TryFoldSourceConstant(source, out var elements)
                || !TryFoldSourceConstant(seed, out var accumulator) || !TryFoldSourceConstant(initial, out var end)
                || !TryResolveOrdinaryCallTarget(suffix, out _) || !TryResolveOrdinaryCallTarget(consume, out _))
            {
                return null;
            }
            var visible = record.Fields.Keys.ToDictionary(key => key, _ => (Term)Nil.Value, StringComparer.Ordinal);
            visible.Add(bound.Name, Nil.Value);
            visible.Add(input.Name, elements);
            var captures = ClosureCaptures.Capture(closure, visible);
            if (captures.Count != 1 || !captures.ContainsKey(bound.Name))
            {
                return null;
            }

            return new(
                record,
                fold,
                closure,
                accumulator,
                elements,
                suffix,
                column,
                end,
                consume
            );
        }

        private bool TryEmitFoldedRecord(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadFoldedRecord(function) is not { } plan)
            {
                return false;
            }

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                plan.Record.Tag,
                plan.Record.Count
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(1, 1, 1);
            SaveOutgoingX(0, 0);
            EmitGeneralClosure(plan.Closure, heapChecked: true, captureRegisters: new Dictionary<string, int> { [plan.Record.Alias!.Name] = 0 });
            owner.EmitConstant(plan.Keys, 2);
            owner.EmitConstant(plan.Initial, 1);
            var at = EmitBranchCall(plan.Fold, location);
            owner.EmitTuplePart(
                0,
                plan.Field,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(plan.End, 1);
            at = EmitBranchCall(plan.Suffix, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            EmitBranchTail(plan.Consume, 1, at);

            return true;
        }

        private sealed record ProjectedKeyPlan(
            Expr.Call Lookup,
            Atom Absent,
            Expr.Call Convert,
            Expr.Call Combine
        );

        private ProjectedKeyPlan? ReadProjectedKey(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable record],
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Literal same },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable selected], Body: Expr.Call
                            {
                                Arguments: [
                            Expr.Call { Arguments: [Expr.Variable input] } convert, Expr.Variable value]
                            } combine
                        }]
                    }
                }]
                || !DistinctBindings(key, record, selected) || !MatchesVariables(lookup.Arguments, key, record)
                || key.Name != input.Name || value.Name != selected.Name || !missing.Equals(same.Value)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(combine, out _)
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return null;
            }
            if (convert.Function == AutoImportNames.AtomToList && owner.ResolvesErlangBif(convert))
            {
                convert = convert with { Module = ErlangModuleNames.Module };
            }
            else if (!TryResolveOrdinaryCallTarget(convert, out _))
            {
                return null;
            }

            return new(
                lookup,
                missing,
                convert,
                combine
            );
        }

        private bool TryEmitProjectedKey(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || ReadProjectedKey(function) is not { } plan)
            {
                return false;
            }
            int found = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            EmitBranchCall(plan.Lookup, location);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(0, plan.Absent.Name, found);
            owner.EmitFrameReturn(2);
            Mark(found);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            var at = EmitBranchCall(plan.Convert, location);
            ReloadOutgoingY(0, 1);
            EmitBranchTail(plan.Combine, 2, at);

            return true;
        }

        private bool TryEmitProjectedKeyTable(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 2 || function.Clauses.Count < 2
                || function.Clauses[0].Body is not Expr.RecordAccess sample || owner.IsDeclaredNative((function.Name, 2)))
            {
                return false;
            }

            var columns = new SortedDictionary<Atom, int>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable source],
                        Body: Expr.RecordAccess { Value: Expr.Variable variable } access
                    }
                    || source.Name != variable.Name || IsWildcard(source) || access.Name != sample.Name || access.Arity != sample.Arity
                    || access.Index <= 0 || access.Index >= sample.Arity || !columns.TryAdd(key, access.Index))
                {
                    return false;
                }
            }
            if (!HasOnlyLocalCalls(
                function,
                2,
                (consumer, site) =>
                ReadProjectedKey(consumer) is { } convert && ReferenceEquals(convert.Lookup, site)
                    && HasOnlyLocalCalls(
                        consumer,
                        2,
                        (enclosing, call) =>
                        ReadFoldedRecord(enclosing) is
                        {
                            Record: var record, Closure.Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable acc],
                                    Body: Expr.Case { Value: Expr.Call invoke }
                                }]
                        }
                        && record.Tag.Name == sample.Name && record.Count == sample.Arity && ReferenceEquals(invoke, call)
                        && DistinctBindings(key, acc, record.Alias!) && MatchesVariables(call.Arguments, key, record.Alias!)
                    )
            ))
            {
                return false;
            }

            var labels = columns.Values.Distinct().Reverse().ToDictionary(field => field, _ => Label());
            owner.EmitMembershipSelect(0, failure, columns.Select(pair => ((Term)pair.Key, labels[pair.Value])));
            foreach (var (column, label) in labels)
            {
                Mark(label);
                owner.EmitTuplePart(1, column, 0);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }
    }
}
