using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Sink get_tuple_element past calls only when the common record
        // test still dominates those calls. The remaining fields are
        // projected together immediately before their first consumer.
        private bool TryEmitSunkProjectionEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts()
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence chain } clause])
            {
                return false;
            }

            int count = chain.Items.TakeWhile(item => item is Expr.Match { Value: Expr.RecordAccess }).Count();
            if (count < 2 || count + function.Arity + 1 >= FirstReservedXRegister
                || ReadBoundRecordReads(clause, chain.Items.Take(count).ToArray()) is not { } reads
                || chain.Items.Skip(count).ToArray() is not [
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call setup },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable second,
                    Value: Expr.Call { Arguments: [Expr.Variable common] } project
                },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                    Value: Expr.Call producer
                },
                    .. var effects,
                    Expr.Case { Value: Expr.Variable tested } decision]
                || effects.Length == 0 || !reads.Columns.TryGetValue(common.Name, out int early)
                || !setup.Arguments.OfType<Expr.Variable>().Any(candidate => candidate.Name == common.Name)
                || !BindColumnCall(ref project)
                || !HasOrdinaryClosedTryTarget(producer)
                || !HasFixedTupleResult(localFunctions[(producer.Function, producer.Arguments.Count)], 2)
                || producer.Arguments.Count < 2 || producer.Arguments.Count >= FirstReservedXRegister
                || right.Name != tested.Name || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Call { Arguments: [var reason] } action
                || ResolveProtectedPair(action, AutoImportNames.Exit) is not { } target
                || !TryFoldSourceConstant(reason, out var argument) || !TryFoldSourceConstant(no, out var result))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().Select(item => item.Name).ToArray();
            var names = new HashSet<string>(parameters.Concat(reads.Columns.Keys), StringComparer.Ordinal);
            if (!BindOnce(
                names,
                first,
                second,
                left,
                right
            ))
            {
                return false;
            }

            int frame = parameters.Length + count + 1;
            int ownerSlot = frame - 1 - reads.Source;
            var stack = new string[frame];
            foreach (var (name, index) in reads.Inputs)
            {
                stack[frame - 1 - index] = name;
            }

            stack[count] = common.Name;
            if (setup.Arguments.Any(item => item is not Expr.Variable) || ReadEntryCall(setup, parameters, stack) is not { } begin)
            {
                return false;
            }

            stack[count - 1] = first.Name;
            var late = reads.Columns.Where(column => column.Key != common.Name)
                .OrderBy(column => column.Value).Select((column, index) =>
                    (column.Key, column.Value, Slot: index == count - 2 ? ownerSlot : count - 2 - index)).ToArray();
            foreach (var field in late)
            {
                stack[field.Slot] = field.Key;
            }

            var loads = producer.Arguments.Select(item => item is Expr.Variable value ? Array.IndexOf(stack, value.Name) : -1).ToArray();
            if (loads.Any(slot => slot < 0) || loads.Distinct().Count() != loads.Length
                || !late.All(field => loads.Contains(field.Slot)))
            {
                return false;
            }

            // copy_retval: the old first argument remains valid up to
            // this call. Its last use frees a home for the second result.
            var later = effects.OfType<Expr.Call>().SelectMany(call => call.Arguments)
                .OfType<Expr.Variable>().Select(input => input.Name).ToHashSet(StringComparer.Ordinal);
            if (later.Contains(stack[loads[0]]) || !later.Contains(second.Name)
                || loads.Skip(1).Where(slot => !later.Contains(stack[slot])).ToArray() is not [var retired])
            {
                return false;
            }

            stack[loads[0]] = second.Name;
            stack[retired] = left.Name;
            stack[0] = right.Name;
            var calls = new List<EntryCall>();
            var lastUse = new Dictionary<int, int>();
            foreach (var effect in effects)
            {
                if (effect is not Expr.Call step || step.Arguments.Any(item => item is not Expr.Variable)
                    || ReadEntryCall(step, [], stack) is not { } plan)
                {
                    return false;
                }

                foreach (var move in plan.SavedInputs ?? [])
                {
                    lastUse[move.Source] = calls.Count;
                }

                calls.Add(plan);
            }

            int mismatch = Label();
            int positive = Label();
            int negative = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                mismatch,
                XRegisterTag,
                reads.Source,
                Term.A(reads.First.Name),
                reads.First.Arity
            );
            EmitFrameAllocation(function.Arity, frame);
            EmitFrameInitialization(0, count);
            for (int index = function.Arity - 1; index >= 0; index--)
            {
                SaveOutgoingX(index, frame - 1 - index);
            }

            EmitSavedTupleField(
                XRegisterTag,
                reads.Source,
                early,
                count
            );
            owner.EmitOrderedTailMoves(begin.Moves, begin.Constants, begin.SavedInputs);
            var at = EmitBranchCall(setup with
            {
                Module = begin.Module
            }, location);
            SaveOutgoingX(0, count - 1);
            ReloadOutgoingY(count, 0);
            at = EmitBranchCall(project, at);
            foreach (var field in late)
            {
                EmitSavedTupleField(
                    YRegisterTag,
                    ownerSlot,
                    field.Value,
                    field.Slot
                );
            }

            // Place argument copies before the delayed result copy.
            // X0 still holds the previous result, so the first argument
            // uses the first register beyond the outgoing arguments.
            int scratch = loads.Length;
            int[] copies = [.. Enumerable.Range(1, loads.Length - 1).Reverse(), 0];
            foreach (int position in IndependentCallMoveOrder(copies.Length + 1))
            {
                if (position == copies.Length)
                {
                    SaveOutgoingX(0, loads[0]);
                    continue;
                }

                int destination = copies[position];
                ReloadOutgoingY(loads[destination], destination == 0 ? scratch : destination);
            }

            owner.EmitSlotKills([retired]);
            owner.MoveToX0(XRegisterTag, scratch);
            at = EmitBranchCall(producer, at);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                retired
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            for (int index = 0; index < calls.Count; index++)
            {
                var plan = calls[index];
                int[] expired = lastUse.Where(pair => pair.Key != 0 && pair.Value == index)
                    .Select(pair => pair.Key).Order().ToArray();
                owner.EmitOrderedTailMoves(
                    plan.Moves,
                    plan.Constants,
                    plan.SavedInputs,
                    expired
                );
                at = EmitBranchCall(plan.Call with
                {
                    Module = plan.Module
                }, at);
            }

            owner.Op(SelectValue, YRegisterTag, 0);
            owner.EmitMembershipSelectTable(invalid, [(Term.A(ErlangBooleanAtoms.False), negative),
                (Term.A(ErlangBooleanAtoms.True), positive)]);
            Mark(positive);
            owner.EmitConstant(argument, 0);
            EmitProtectedProjectionTail(target, frame, at);
            Mark(negative);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(frame);
            Mark(invalid);
            if (decision.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(decision.PreprocessorFile ?? location.File, decision.SourceLine));
            }

            owner.Op(CaseEnd, YRegisterTag, 0);
            EmitColumnRecordFailure(
                mismatch,
                reads.First,
                XRegisterTag,
                reads.Source
            );

            return true;
        }
    }
}
