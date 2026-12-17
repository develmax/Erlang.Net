using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CountEffect(Expr.Call Call, Term Value);

        private CountEffect? ReadCountEffect(Expr expression) =>
            expression is Expr.Call { Arguments: [var argument] } call && TryResolveOrdinaryCallTarget(call, out _)
                && TryFoldSourceConstant(argument, out var value) ? new(call, value) : null;

        private void EmitCountEffect(CountEffect effect, BeamSourceLocation at, int? frame = null)
        {
            owner.EmitConstant(effect.Value, 0);
            if (frame is int size)
            {
                EmitRetiredBranch(effect.Call, size, at);
            }
            else
            {
                EmitBranchCall(effect.Call, at);
            }
        }

        private sealed record CountArm(Integer Key, CountEffect Action);

        private sealed record CountCase(
            Term Key,
            CountEffect First,
            Expr.RecordAccess Flag,
            Expr.Call Before,
            CountArm[] Arms,
            ColumnListCall Fallback,
            CountEffect Tail
        );

        private CountCase? ReadCountCase(Expr body, string name, Erlang.Pattern.Variable state)
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.If
                    {
                        Clauses: [
                        { Patterns: [], Guard: var test, Body: var initial },
                        {
                            Patterns: [], Guard: var rest, Body: Expr.Sequence
                            {
                                Items: [
                        Expr.If
                                {
                                    Clauses: [
                                    { Patterns: [], Guard: Expr.RecordAccess { Value: Expr.Variable source } flag, Body: Expr.Call { Arguments: [] } before },
                                    { Patterns: [], Guard: var guard, Body: var ignored }]
                                },
                        Expr.If inner]
                            }
                        }]
                    }, var last]
                }
                || !IsDefaultGuard(rest) || !IsDefaultGuard(guard) || !TryFoldSourceConstant(ignored, out _)
                || source.Name != state.Name || !TryResolveOrdinaryCallTarget(before, out _)
                || ReadConstantComparison(test, name) is not { } key || ReadCountEffect(initial) is not { } first
                || ReadCountEffect(last) is not { } tail || inner.Clauses.Count < 3 || !IsDefaultGuard(inner.Clauses[^1].Guard)
                || ReadColumnList(inner.Clauses[^1].Body, 1, 1) is not { Values: [Expr.Variable value] } fallback || value.Name != name)
            {
                return null;
            }

            var arms = new Dictionary<Integer, CountEffect>();
            foreach (var clause in inner.Clauses.SkipLast(1))
            {
                if (clause.Patterns.Count != 0 || ReadConstantComparison(clause.Guard, name) is not Integer number
                    || key.Equals(number) || ReadCountEffect(clause.Body) is not { } effect || !arms.TryAdd(number, effect))
                {
                    return null;
                }
            }

            return new(
                key,
                first,
                flag,
                before,
                arms.OrderByDescending(pair => pair.Key.Value).Select(pair => new CountArm(pair.Key, pair.Value)).ToArray(),
                fallback,
                tail
            );
        }

        private static IEnumerable<Expr> CountConjuncts(Expr guard)
        {
            if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } pair)
            {
                return CountConjuncts(pair.Left).Concat(CountConjuncts(pair.Right));
            }

            return [guard];
        }

        private bool TryEmitReducedCounts(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable data]
                    }, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.If
                        {
                            Clauses: [
                            { Patterns: [], Guard: { } test, Body: var success },
                            {
                                Patterns: [], Guard: var guard, Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Call { Arguments: [] } before, var summary, Expr.If
                                    {
                                        Clauses: [
                                        { Patterns: [], Guard: var condition, Body: var extra },
                                        { Patterns: [], Guard: var otherwise, Body: var ignored }]
                                    }, var end]
                                }
                            }]
                        }]
                    } series
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Variable reason]
                    }, var shape],
                    Body: Expr.Sequence { Items: [var message, var finish] }
                }]
                || CompareAtoms(accepted, rejected) <= 0 || !DistinctBindings(data, state) || IsWildcard(reason)
                || ReadEventRecord(shape) is not { Alias: null } record || record.Fields.ContainsKey(reason.Name)
                || ReadColumnList(message, 1, 2) is not { Values: [Expr.Variable input, Expr.Variable detail] } error
                || input.Name != reason.Name || !record.Fields.TryGetValue(detail.Name, out int index)
                || ReadCountEffect(finish) is not { } final || !IsDefaultGuard(guard) || !IsDefaultGuard(otherwise)
                || !TryFoldSourceConstant(ignored, out _) || !TryResolveOrdinaryCallTarget(before, out _)
                || ReadCountEffect(extra) is not { } optional || ReadCountEffect(end) is not { } tail || series.Items.Count < 4)
            {
                return false;
            }

            int count = series.Items.Count - 1;
            int size = count + 1;
            int context = count - 1;
            var slots = new Dictionary<string, int>();
            var reads = new List<ContextLookup>();
            foreach (var item in series.Items.SkipLast(1))
            {
                int i = reads.Count;
                int slot = i == count - 2 ? context : i == count - 1 ? 0 : count - 2 - i;
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var value }
                    || !DistinctBindings(data, state, binding) || !slots.TryAdd(binding.Name, slot)
                    || ReadContextLookup(value, data) is not { } lookup)
                {
                    return false;
                }
                reads.Add(lookup);
            }

            var names = slots.Keys.ToArray();
            var conjuncts = CountConjuncts(test).ToArray();
            if (conjuncts.Length != count - 1 || ReadCountCase(success, names[0], state) is not { } cases
                || ReadConstantComparison(condition, names[^1], false) is not { } different
                || ReadColumnList(summary, 1, count - 1) is not { } row
                || row.Values.Any(value => value is not Expr.Variable v || !slots.TryGetValue(v.Name, out int slot) || slot == 0))
            {
                return false;
            }
            var equal = new List<Term>();
            for (int i = 0; i < conjuncts.Length; i++)
            {
                if (ReadConstantComparison(conjuncts[i], names[i + 1]) is not { } literal)
                {
                    return false;
                }
                equal.Add(literal);
            }

            int keep = slots[names[0]];
            int[] all = Enumerable.Range(0, size).ToArray();
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            int totals = Label();
            int present = Label();
            int choose = Label();
            var targets = cases.Arms.Select(arm => (arm.Key, arm.Action, Target: Label())).ToArray();
            int general = Label();
            int join = Label();
            int other = Label();
            int done = Label();
            int fault = Label();
            owner.EmitMembershipSelect(2, failure, [((Term)rejected, fault), ((Term)accepted, totals)]);
            Mark(totals);
            EmitFrameAllocation(4, size);
            EmitFrameInitialization(0, context);
            SaveOutgoingX(3, context);
            SaveOutgoingX(1, count);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = location;
            for (int i = 0; i < count; i++)
            {
                if (i != 0)
                {
                    ReloadOutgoingY(context, 1);
                }
                if (i == count - 1)
                {
                    SaveOutgoingX(0, context);
                }
                at = EmitContextLookup(reads[i], at);
                if (i != count - 2)
                {
                    SaveOutgoingX(0, slots[names[i]]);
                }
            }

            for (int i = 1; i < count; i++)
            {
                owner.Op(ExactEqualTest, LabelTag, other);
                owner.Operand(i == count - 1 ? XRegisterTag : YRegisterTag, slots[names[i]]);
                owner.LiteralOperand(equal[i - 1]);
            }
            owner.Op(ExactEqualTest, LabelTag, present);
            owner.Operand(YRegisterTag, keep);
            owner.LiteralOperand(cases.Key);
            owner.EmitSlotKills(all);
            EmitCountEffect(cases.First, at);
            JumpTo(join);
            Mark(present);
            EmitFlagTest(
                cases.Flag,
                YRegisterTag,
                count,
                0,
                choose
            );
            owner.EmitSlotKills(all.Where(slot => slot != keep).ToArray());
            EmitBranchCall(cases.Before, at);
            Mark(choose);
            owner.Op(SelectValue, YRegisterTag, keep);
            owner.EmitMembershipSelectTable(general, targets.Reverse().Select(item => ((Term)item.Key, item.Target)).ToArray());
            foreach (var arm in targets)
            {
                Mark(arm.Target);
                owner.EmitSlotKills([keep]);
                EmitCountEffect(arm.Action, location);
                JumpTo(join);
            }
            Mark(general);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, keep), null, 1);
            owner.EmitSlotKills([keep]);
            owner.EmitConstant(cases.Fallback.Prefix[0], 0);
            EmitBranchCall(cases.Fallback.Call, location);
            Mark(join);
            EmitCountEffect(cases.Tail, location, size);

            Mark(other);
            owner.EmitSlotKills([count]);
            at = EmitBranchCall(before, at);
            EmitOwnedRecordHeap((count - 1) * ConsHeapWords, 0);
            for (int i = row.Values.Count - 1; i >= 0; --i)
            {
                int source = slots[((Expr.Variable)row.Values[i]).Name];
                EmitBranchCons(() => owner.Operand(YRegisterTag, source), i == row.Values.Count - 1 ? null : 0, i == 0 ? 1 : 0);
            }
            owner.EmitSlotKills(Enumerable.Range(1, count - 1).ToArray());
            owner.EmitConstant(row.Prefix[0], 0);
            at = EmitBranchCall(row.Call, at);
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(different);
            owner.EmitSlotKills([0]);
            EmitCountEffect(optional, at);
            Mark(done);
            EmitCountEffect(tail, location, size);

            Mark(fault);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                record.Tag,
                record.Count
            );
            EmitFrameAllocation(4, 0, 2 * ConsHeapWords);
            owner.EmitTuplePart(1, index, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 0, 1);
            owner.EmitConstant(error.Prefix[0], 0);
            EmitCountEffect(final, EmitBranchCall(error.Call, location), 0);

            return true;
        }
    }
}
