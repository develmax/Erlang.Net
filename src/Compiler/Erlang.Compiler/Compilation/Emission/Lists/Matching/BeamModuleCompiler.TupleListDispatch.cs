using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleListCall(
            Atom Tag,
            Expr.Call? Prefix,
            Expr.Call Call,
            Term Constant
        );

        private sealed record ProjectedListSeries(
            Expr.Call Tail,
            int[] Fields,
            Expr.Call[] Calls,
            Term?[] Elements
        );

        private bool TryEmitProjectedListSeries(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selector, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable list],
                            Guard: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Variable checkedList], DynamicRemote: false } test,
                            Body: Expr.Variable kept
                        }, _, _, ..]
                    } choice
                }]
                || IsWildcard(input) || selector.Name != input.Name || IsWildcard(list)
                || list.Name != checkedList.Name || list.Name != kept.Name || !owner.ResolvesErlangBif(test))
            {
                return false;
            }

            var plans = new SortedDictionary<int, ProjectedListSeries>();
            foreach (var row in choice.Clauses.Skip(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple tuple],
                        Body: Expr.Call { Arguments: [Expr.List { Tail: null, Items: var elements }] } tail
                    }
                    || tuple.Items.Count is < 2 or >= FirstReservedXRegister || !BindActionCall(ref tail)
                    || !tuple.Items.All(field => field is Erlang.Pattern.Variable))
                {
                    return false;
                }

                var names = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                if (!DistinctBindings([input, .. names]))
                {
                    return false;
                }

                var constants = new Term?[elements.Count];
                var ordinals = new List<int>();
                var calls = new List<Expr.Call>();
                for (int i = 0; i < elements.Count; i++)
                {
                    Expr item = elements[i];
                    if (TryFoldSourceConstant(item, out var constant))
                    {
                        constants[i] = constant;
                        continue;
                    }

                    if (item is Expr.Call { Arguments: [var argument] } call && BindActionCall(ref call))
                    {
                        calls.Add(call);
                        item = argument;
                    }

                    if (item is not Expr.Variable variable)
                    {
                        return false;
                    }

                    int field = Array.FindIndex(names, name => name.Name == variable.Name);
                    if (field < 0 || ordinals.Contains(field))
                    {
                        return false;
                    }

                    ordinals.Add(field);
                }

                // A single register suffices for the final value only if the
                // rightmost cons uses it before overwriting the destination.
                if (ordinals.Count != names.Length || constants[^1] is not null
                    || calls.Count != 0 && calls.Count != names.Length
                    || !plans.TryAdd(names.Length, new(
                        tail,
                        [.. ordinals],
                        [.. calls],
                        constants
                    )))
                {
                    return false;
                }
            }

            int tuples = Label();
            var arms = plans.Reverse().Select(pair => (Arity: pair.Key, Start: Label(), Plan: pair.Value)).ToArray();
            int fail = Label();
            owner.Op(IsList, LabelTag, tuples);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(tuples);
            owner.EmitTupleArityDispatch(fail, arms.Reverse().Select(arm => (arm.Arity, arm.Start)).ToArray());
            foreach (var arm in arms)
            {
                Mark(arm.Start);
                EmitProjectedListSeries(arm.Plan);
            }

            Mark(fail);
            owner.EmitLine(new(choice.PreprocessorFile ?? location.File, choice.SourceLine));
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }

        private void EmitProjectedListSeries(ProjectedListSeries plan)
        {
            int last = plan.Fields.Length - 1;
            int words = plan.Elements.Length * ConsHeapWords;
            var at = location;
            bool acrossCalls = plan.Calls.Length != 0;
            if (acrossCalls)
            {
                // Keep one root for all unconsumed projections. Its interval
                // ends at the final read, before spilling the previous call.
                EmitBranchFrame(1, last - 1);
                owner.EmitTuplePart(0, plan.Fields[0], 0);
                at = EmitBranchCall(plan.Calls[0], at);
                for (int i = 1; i <= last; i++)
                {
                    owner.EmitTuplePart(
                        last - 1,
                        plan.Fields[i],
                        1,
                        YRegisterTag
                    );
                    SaveOutgoingX(0, Slot(i - 1));
                    owner.MoveToX0(XRegisterTag, 1);
                    at = EmitBranchCall(plan.Calls[i], at);
                }
                EmitOwnedRecordHeap(words, 1);
            }
            else
            {
                EmitOwnedRecordHeap(words, 1);
                for (int i = 0; i <= last; i++)
                {
                    owner.EmitTuplePart(0, plan.Fields[i], i == last ? 0 : i + 1);
                }
            }

            int field = last;
            for (int i = plan.Elements.Length - 1; i >= 0; i--)
            {
                int? rest = i == plan.Elements.Length - 1 ? null : 0;
                if (plan.Elements[i] is { } constant)
                {
                    EmitBranchCons(() => owner.LiteralOperand(constant), rest, 0);
                    continue;
                }

                int register = field == last ? 0 : acrossCalls ? Slot(field) : field + 1;
                int tag = acrossCalls && field != last ? YRegisterTag : XRegisterTag;
                EmitBranchCons(() => owner.Operand(tag, register), rest, 0);
                field--;
            }

            if (acrossCalls)
            {
                EmitBranchTail(plan.Tail, last, at);
            }
            else
            {
                EmitPreparedTail(plan.Tail, at);
            }

            int Slot(int result) => result == last - 1 ? last - 1 : last - 2 - result;
        }

        private bool TryEmitTupleListDispatch(FunctionDefinition function)
        {
            if (function.Arity == 1)
            {
                return TryEmitProjectedListSeries(function);
            }

            if (recursiveClosure is not null || function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable retained, Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable parameter, Expr.Literal literal,
                        Expr.List { Items: [Expr.Variable original], Tail: null }]
                    } fallback
                }]
                || !DistinctBindings(retained, input) || parameter.Name != retained.Name || original.Name != input.Name
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, TupleListCall>>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable context,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _, ..] members }]
                    }
                    || !IndependentVariables(members.Skip(1), context) || IsWildcard(context) || members.Skip(1).Any(IsWildcard))
                {
                    return false;
                }

                var fields = members.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                Expr.Call? prefix = null;
                Expr body = clause.Body;
                if (body is Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call transform }, var tail] })
                {
                    if (fields.Length < 2 || !DistinctBindings([context, result, .. fields])
                        || !MatchesVariables(transform.Arguments, fields[^1]) || !TryResolveOrdinaryCallTarget(transform, out _))
                    {
                        return false;
                    }
                    fields = [result, .. fields.SkipLast(1)];
                    prefix = transform;
                    body = tail;
                }

                if (body is not Expr.Call
                    {
                        Arguments: [Expr.Variable source, Expr.Literal format,
                        Expr.List { Items: var values, Tail: null }]
                    } call || source.Name != context.Name
                    || !MatchesVariables(values, fields) || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                if (!groups.TryGetValue(members.Count, out var alternatives))
                {
                    groups.Add(members.Count, alternatives = new(Comparer<Atom>.Create(CompareAtoms)));
                }
                if (!alternatives.TryAdd(tag, new(
                    tag,
                    prefix,
                    call,
                    format.Value
                )))
                {
                    return false;
                }
            }

            if (groups.Count < 2 || !groups.Values.Any(group => group.Count > 1))
            {
                return false;
            }

            var cases = groups.Reverse().Select(pair => (Arity: pair.Key, Start: Label(),
                Arms: pair.Value.Values.Reverse().Select(arm => (Action: arm, Target: pair.Value.Count == 1 ? 0 : Label())).ToArray()))
                .ToArray();
            int other = Label();
            owner.EmitTupleArityDispatch(other, cases.Reverse().Select(group => (group.Arity, group.Start)).ToArray(), register: 1);
            foreach (var group in cases)
            {
                Mark(group.Start);
                bool shared = group.Arms.Length > 1;
                owner.EmitTuplePart(1, 0, 2);
                if (shared)
                {
                    for (int i = 1; i < group.Arity; i++)
                    {
                        owner.EmitTuplePart(1, i, i + 2);
                    }
                    owner.EmitMembershipSelect(2, other, group.Arms.Reverse().Select(arm => ((Term)arm.Action.Tag, arm.Target)));
                }
                foreach (var (arm, target) in group.Arms)
                {
                    if (shared)
                    {
                        Mark(target);
                    }
                    else
                    {
                        owner.EmitAtomTest(2, arm.Tag.Name, other);
                    }
                    EmitTupleListBody(arm, group.Arity - 1, shared);
                }
            }
            Mark(other);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 2);
            owner.EmitConstant(literal.Value, 1);
            EmitPreparedTail(fallback, location);

            return true;
        }

        private void EmitTupleListBody(TupleListCall arm, int count, bool shared)
        {
            int words = count * ConsHeapWords;
            if (arm.Prefix is null)
            {
                EmitOwnedRecordHeap(words, shared ? count + 3 : 2);
                if (!shared)
                {
                    for (int i = 1; i <= count; i++)
                    {
                        owner.EmitTuplePart(1, i, i == count ? 1 : i + 1);
                    }
                }
                for (int i = count; i > 0; i--)
                {
                    int register = shared ? i + 2 : i == count ? 1 : i + 1;
                    EmitBranchCons(() => owner.Operand(XRegisterTag, register), i == count ? null : 1, i == 1 ? 2 : 1);
                }
                owner.EmitConstant(arm.Constant, 1);
                EmitPreparedTail(arm.Call, location);

                return;
            }

            int slots = shared ? count : 2;
            if (shared)
            {
                EmitFrameAllocation(count + 3, slots);
                for (int i = 0; i < count - 1; i++)
                {
                    SaveOutgoingX(i + 3, i);
                }
                SaveOutgoingX(0, count - 1);
                owner.MoveToX0(XRegisterTag, count + 2);
            }
            else
            {
                EmitBranchFrame(2, 0);
                owner.EmitTuplePart(1, count, 0);
            }
            var at = EmitBranchCall(arm.Prefix, location);
            EmitOwnedRecordHeap(words, 1);
            if (!shared)
            {
                for (int i = 1; i < count; i++)
                {
                    owner.EmitTuplePart(
                        0,
                        i,
                        i,
                        YRegisterTag
                    );
                }
            }
            for (int i = count - 1; i > 0; i--)
            {
                int register = shared ? i - 1 : i;
                EmitBranchCons(() => owner.Operand(shared ? YRegisterTag : XRegisterTag, register),
                    i == count - 1 ? null : shared ? 1 : i + 1, shared ? 1 : i);
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 2);
            owner.EmitConstant(arm.Constant, 1);
            ReloadOutgoingY(slots - 1, 0);
            EmitBranchTail(arm.Call, slots, at);
        }
    }
}
