using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LookupVersion(EventRecord Input, int Frame, Action<int, List<Action>, int> Emit);

        private bool TryEmitKeyedVersions(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity != 2 || function.Clauses.Count < 2)
                return false;

            var plans = new List<LookupVersion>();
            var sizes = new HashSet<int>();
            foreach (var arm in function.Clauses)
            {
                if (arm is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Tuple tuple],
                        Body: Expr.Sequence sequence
                    } || ReadEventRecord(tuple) is not { } row || !sizes.Add(row.Count)
                    || IsWildcard(first) || row.Fields.ContainsKey(first.Name))
                    return false;

                var plan = ReadLookupVersion(first, row, sequence) ?? ReadExpandedVersion(first, row, sequence);
                if (plan is null)
                    return false;

                plans.Add(plan);
            }

            var returns = plans.Where(p => p.Frame > 0).Select(p => p.Frame).Distinct().ToDictionary(size => size, _ => Label());
            var pending = plans.GroupBy(p => p.Frame).ToDictionary(g => g.Key, g => g.Count());
            var failures = new List<Action>();
            var labels = plans.ToDictionary(item => item.Input.Count, _ => Label());
            owner.EmitTupleArityDispatch(failure, labels.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value)).ToArray(), 1);
            foreach (var plan in plans.OrderByDescending(item => item.Input.Count))
            {
                Mark(labels[plan.Input.Count]);
                owner.EmitTuplePart(1, 0, 2);
                int returnLabel = returns.GetValueOrDefault(plan.Frame);
                plan.Emit(failure, failures, returnLabel);

                if (plan.Frame != 0 && --pending[plan.Frame] == 0)
                {
                    Mark(returnLabel);
                    owner.EmitFrameReturn(plan.Frame);
                }
            }

            foreach (var emit in failures)
                emit();

            return true;
        }

        private LookupVersion? ReadExpandedVersion(Erlang.Pattern.Variable first, EventRecord row, Expr.Sequence sequence)
        {
            if (sequence.Items is not [
                    Expr.Match { Pattern: Erlang.Pattern.Variable created, Value: Expr.Call { Arguments: [Expr.Call { Arguments: [] } load] } map },
                    Expr.Call { Arguments: [Expr.Variable same, Expr.Tuple { Items: [Expr.Literal key, ..] } fields] } tail]
                || first.Name != same.Name || !DistinctBindings(first, created) || row.Fields.ContainsKey(created.Name)
                || row.Count >= FirstReservedXRegister || !new[] { load, map, tail }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return null;

            var positions = new List<int>();
            foreach (var value in fields.Items.Skip(1))
            {
                if (value is not Expr.Variable source || source.Name != created.Name && !row.Fields.ContainsKey(source.Name))
                    return null;

                positions.Add(source.Name == created.Name ? 0 : row.Fields[source.Name]);
            }

            var selected = positions.Where(index => index != 0).Distinct().Order().ToArray();

            return new(
                row,
                0,
                (failure, _, _) =>
            {
                TestVersionLiteral(2, row.Tag, failure);
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                var at = EmitBranchCall(load, location);
                at = EmitBranchCall(map, at);
                EmitOwnedRecordHeap(fields.Items.Count + 1, 1);
                for (int i = 0; i < selected.Length; i++)
                    EmitSavedRecordField(0, selected[i], i + 1);

                owner.EmitTupleHeader(XRegisterTag, fields.Items.Count, 1);
                owner.LiteralOperand(key.Value);
                foreach (int index in positions)
                    owner.Operand(XRegisterTag, Array.IndexOf(selected, index) + 1);

                ReloadOutgoingY(1, 0);
                EmitProtectedProjectionTail(tail, 2, at);
            }
            );
        }

        private void TestVersionLiteral(int register, Term expected, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
            owner.LiteralOperand(expected);
        }

        private LookupVersion? ReadLookupVersion(Erlang.Pattern.Variable first, EventRecord row, Expr.Sequence sequence)
        {
            if (sequence.Items is not [
                    Expr.Call { Arguments: [.., Expr.List { Tail: null, Items: [Expr.Variable actor, ..] } payload] } trace,
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable source } read,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal expected], Body: Expr.Literal yes },
                        { Guard: null, Patterns: [var wildcard], Body: Expr.Literal no }]
                    }
                },
                    var observe, ..,
                    Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Tuple tuple },
                    Expr.Case
                {
                    Value: Expr.Call lookup, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal miss], Body: Expr.Case handle },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable hit], Body: Expr.Variable result }]
                }]
                || !IsWildcard(wildcard) || first.Name != actor.Name || source.Name != actor.Name || read.Index <= 0 || read.Index >= read.Arity
                || hit.Name != result.Name || !MatchesVariables(lookup.Arguments, token) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || ReadContextualEffect(observe, selected) is not { } after || tuple.Items.Count >= FirstReservedXRegister)
                return null;

            var names = row.Fields.Keys.Append(first.Name).ToHashSet(StringComparer.Ordinal);
            if (!BindOnce(names, selected, token))
                return null;

            var args = payload.Items.OfType<Expr.Variable>().Select(value => new Erlang.Pattern.Variable(value.Name)).ToArray();
            if (args.Length < 2 || !DistinctBindings(args) || args.Skip(1).Any(variable => !row.Fields.ContainsKey(variable.Name))
                || ReadContextualEffect(trace, args) is not { } before)
                return null;

            var preparation = sequence.Items.Skip(3).SkipLast(2).ToArray();
            int width = tuple.Items.Count;
            int hidden = width - args.Length;
            if (hidden is not (1 or 2))
                return null;

            int last = width - 1;
            var slots = new Dictionary<string, int>(StringComparer.Ordinal) { [selected.Name] = width };
            for (int i = 1; i < args.Length; i++)
                slots.Add(args[i].Name, last - i);

            var visible = slots.Keys.ToHashSet(StringComparer.Ordinal);
            Func<BeamSourceLocation, List<Action>, BeamSourceLocation>? prepare = null;
            if (preparation.Length != 0)
            {
                if (hidden != 1 || ReadMappedVersion(preparation, slots, names) is not { } transform)
                    return null;

                prepare = transform;
            }

            // The two alternatives extend the same incoming scope independently.
            if (IsWildcard(hit) || names.Contains(hit.Name))
            {
                return null;
            }

            var delayed = new List<int>();
            var key = new List<int>();
            foreach (var item in tuple.Items)
            {
                if (item is not Expr.Variable variable)
                    return null;

                if (!slots.TryGetValue(variable.Name, out int slot))
                {
                    if (!row.Fields.TryGetValue(variable.Name, out int index) || visible.Contains(variable.Name) || delayed.Count == hidden)
                        return null;

                    delayed.Add(index);
                    slot = delayed.Count == hidden ? last : delayed.Count;
                    slots.Add(variable.Name, slot);
                }

                key.Add(slot);
            }

            if (delayed.Count != hidden || key.Distinct().Count() != width
                || ReadVersionMiss(
                    handle,
                    names,
                    slots,
                    key.ToArray(),
                    token
                ) is not { } resolve)
                return null;

            return new(
                row,
                width + 1,
                (failure, failures, pass) =>
            {
                int invalid = Label();
                int different = Label();
                int join = Label();
                if (hidden == 1)
                    owner.EmitTuplePart(1, delayed[0], 3);

                TestVersionLiteral(2, row.Tag, failure);
                EmitFrameAllocation(hidden == 1 ? 4 : 2, width + 1, before.Words);
                EmitFrameInitialization(0, hidden);
                SaveOutgoingX(hidden == 1 ? 3 : 1, last);
                SaveOutgoingX(0, width);
                for (int i = 1; i < args.Length; i++)
                    SaveRequestField(1, row.Fields[args[i].Name], last - i);

                PrepareContextualEffect(before, args.Select((_, i) => (YRegisterTag, i == 0 ? width : last - i)).ToArray());
                var at = EmitBranchCall(before.Call, location);
                owner.EmitRecordTest(
                    invalid,
                    YRegisterTag,
                    width,
                    Term.A(read.Name),
                    read.Arity
                );
                EmitSavedRecordField(width, read.Index, 0);
                TestVersionLiteral(0, expected.Value, different);
                owner.EmitConstant(yes.Value, width, YRegisterTag);
                owner.Op(Jump, LabelTag, join);
                Mark(different);
                owner.EmitConstant(no.Value, width, YRegisterTag);
                Mark(join);
                EmitOwnedRecordHeap(after.Words, 0);
                PrepareContextualEffect(after, (YRegisterTag, width));
                at = EmitBranchCall(after.Call, at);
                if (prepare is not null)
                    at = prepare(at, failures);
                EmitOwnedRecordHeap(width + 1, 0);
                if (hidden == 2)
                {
                    for (int i = 0; i < hidden; i++)
                    {
                        owner.Op(GetTupleElement, YRegisterTag, last);
                        owner.Operand(BeamWire.UnsignedTag, delayed[i]);
                        owner.Operand(YRegisterTag, i == hidden - 1 ? last : i + 1);
                    }
                }

                owner.EmitTupleHeader(YRegisterTag, width, 0);
                foreach (int slot in key)
                    owner.Operand(YRegisterTag, slot);

                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(lookup, at);
                TestVersionLiteral(0, miss.Value, pass);
                resolve(at, failures, pass);
                failures.Add(() =>
                {
                    Mark(invalid);
                    EmitSavedRecordFailure(read, width);
                });
            }
            );
        }

        private Func<BeamSourceLocation, List<Action>, BeamSourceLocation>? ReadMappedVersion(
            Expr[] sequence, Dictionary<string, int> slots, HashSet<string> names)
        {
            if (sequence[0] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Case { Value: Expr.Variable input } choice
                }
                || !slots.Remove(input.Name, out int index) || !BindOnce(names, mapped))
                return null;

            slots.Add(mapped.Name, index);
            var rows = new List<(Term Key, Term Result)>();
            foreach (var arm in choice.Clauses)
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal key], Body: Expr.Literal result }
                    || key.Value is not (Integer or Atom) || rows.Any(row => !CompatibleSelectKeys(key.Value, row.Key)))
                    return null;

                rows.Add((key.Value, result.Value));
            }

            if (rows.Count < 2)
                return null;

            var effects = new List<(Expr.Call Call, Term Key, int Slot)>();
            foreach (var expression in sequence.Skip(1))
            {
                if (ReadVersionEffect(expression, slots) is not { } effect)
                    return null;

                effects.Add(effect);
            }

            return (at, failures) =>
            {
                int invalid = Label();
                int ready = Label();
                var ordered = rows.OrderBy(pair => pair.Key, Comparer<Term>.Create((x, y) => TermOrder.Compare(x, y, exact: true)))
                    .Select(pair => (pair.Key, pair.Result, Label: TermOrder.Compare(pair.Key, pair.Result, exact: true) == 0 ? ready : Label()))
                    .ToArray();
                owner.Op(SelectValue, YRegisterTag, index);
                owner.EmitMembershipSelectTable(invalid, ordered.Select(pair => (pair.Key, pair.Label)).ToArray());
                var writes = ordered.Reverse().Where(pair => pair.Label != ready).ToArray();
                for (int i = 0; i < writes.Length; i++)
                {
                    Mark(writes[i].Label);
                    owner.EmitConstant(writes[i].Result, index, YRegisterTag);
                    if (i < writes.Length - 1)
                        owner.Op(Jump, LabelTag, ready);
                }

                Mark(ready);
                foreach (var effect in effects)
                {
                    ReloadOutgoingY(effect.Slot, 1);
                    owner.EmitConstant(effect.Key, 0);
                    at = EmitBranchCall(effect.Call, at);
                }

                failures.Add(() =>
                {
                    Mark(invalid);
                    owner.EmitLine(CaseSourceLocation(choice) ?? location);
                    owner.Op(CaseEnd, YRegisterTag, index);
                });

                return at;
            };
        }

        private (Expr.Call Call, Term Key, int Slot)? ReadVersionEffect(Expr expression, Dictionary<string, int> slots) =>
            expression is Expr.Call { Arguments: [Expr.Literal key, Expr.Variable value] } call
                && TryResolveOrdinaryCallTarget(call, out _) && slots.TryGetValue(value.Name, out int slot)
                ? (call, key.Value, slot) : null;

        private Action<BeamSourceLocation, List<Action>, int>? ReadVersionMiss(
            Expr.Case decision,
            HashSet<string> names,
            Dictionary<string, int> slots,
            int[] key,
            Erlang.Pattern.Variable token
        )
        {
            if (decision.Value is not Expr.Call fetch || !TryResolveOrdinaryCallTarget(fetch, out _))
                return null;

            if (decision.Clauses is not [var success, { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable fallback }]
                || other.Name != fallback.Name || names.Contains(other.Name))
                return ReadJoinedVersion(
                    decision,
                    names,
                    slots,
                    key,
                    token
                );

            if (fetch.Arguments.Count != key.Length
                || fetch.Arguments.Where((arg, i) => arg is not Expr.Variable name || !slots.TryGetValue(name.Name, out int slot) || slot != key[i]).Any()
                || ReadVersionStore(
                    success,
                    names,
                    slots,
                    token,
                    key.Length,
                    false
                ) is not { } store)
                return null;

            var clear = key.Where(slot => slot != store.Context).Order().ToArray();

            return (at, _, pass) =>
            {
                foreach (int i in Enumerable.Range(0, key.Length).OrderBy(i => key[i]))
                    ReloadOutgoingY(key[i], i);

                ClearDetailSlots(clear);
                at = EmitBranchCall(fetch, at);
                EmitDetailRecordTest(
                    0,
                    2,
                    store.Tag,
                    pass
                );
                store.Write(at);
            };
        }

        private (Atom Tag, int Context, Action<BeamSourceLocation> Write)? ReadVersionStore(
            Clause arm,
            HashSet<string> existing,
            Dictionary<string, int> slots,
            Erlang.Pattern.Variable token,
            int width,
            bool saved
        )
        {
            if (arm is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Tuple
                            {
                                Items: [Expr.Literal marker, Expr.Variable used, Expr.Variable extra]
                            }
                        },
                    Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Variable key, Expr.Variable pair] }] } save,
                    .., Expr.Variable result]
                    } sequence
                }
                || !DistinctBindings(field, bound) || existing.Contains(field.Name) || existing.Contains(bound.Name)
                || !TryResolveOrdinaryCallTarget(save, out _) || !slots.TryGetValue(extra.Name, out int context)
                || saved && context == width || used.Name != field.Name || result.Name != bound.Name || pair.Name != bound.Name || key.Name != token.Name)
                return null;

            var effects = new List<(Expr.Call Call, Term Key, int Slot)>();
            foreach (var call in sequence.Items.Skip(2).SkipLast(1))
            {
                if (!saved || ReadVersionEffect(call, slots) is not { } effect || effect.Slot != width - (sequence.Items.Count - 3) + effects.Count)
                    return null;

                effects.Add(effect);
            }

            return (tag, context, at =>
            {
                const int dataWidth = 3;
                const int pairWidth = 2;
                EmitOwnedRecordHeap(dataWidth + pairWidth + 2, saved ? 0 : 1);
                if (saved)
                    EmitSavedRecordField(width, 1, 0);
                else
                    owner.EmitTuplePart(0, 1, 0);

                owner.EmitTupleHeader(YRegisterTag, dataWidth, width);
                owner.LiteralOperand(marker.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, context);
                owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (YRegisterTag, width));
                int pending = effects.Count;
                EmitRangeTrim(width - pending, pending + 1);
                at = EmitBranchCall(save, at);
                foreach (var effect in effects)
                {
                    ReloadOutgoingY(0, 1);
                    EmitRangeTrim(1, pending--);
                    owner.EmitConstant(effect.Key, 0);
                    at = EmitBranchCall(effect.Call, at);
                }

                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }
            );
        }

        private Action<BeamSourceLocation, List<Action>, int>? ReadJoinedVersion(
            Expr.Case decision,
            HashSet<string> names,
            Dictionary<string, int> slots,
            int[] key,
            Erlang.Pattern.Variable token
        )
        {
            if (decision is not
                {
                    Value: Expr.Call { Arguments: [Expr.Variable item, Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] }] } resolve,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable left, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable right]
                        }],
                        Body: Expr.Sequence { Items: [var notify, Expr.Case { Value: Expr.Call query, Clauses: [var found, var failed] } lookup] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom empty }], Body: Expr.Tuple
                        {
                            Items: [
                            Expr.Literal error, Expr.Literal reason, Expr.Tuple { Items: [Expr.Literal detail, ..] } info]
                        }
                    }]
                }
                || !slots.TryGetValue(item.Name, out int data) || !slots.TryGetValue(a.Name, out int low) || !slots.TryGetValue(b.Name, out int high)
                || !DistinctBindings(left, right) || !IndependentVariables([ignored], left, right) || !BindOnce(names, left, right)
                || !IsWildcard(ignored) && !names.Add(ignored.Name) || ReadContextualEffect(notify, left, right) is not { } report
                || !TryResolveOrdinaryCallTarget(query, out _) || !IndependentValues(
                    low,
                    high,
                    data,
                    key.Length
                )
                || query.Arguments.Count >= FirstReservedXRegister)
                return null;

            var details = new List<int>();
            foreach (var argument in info.Items.Skip(1))
            {
                if (argument is not Expr.Variable field || !slots.TryGetValue(field.Name, out int slot))
                    return null;

                details.Add(slot);
            }

            int width = key.Length;
            var active = slots.Where(pair => pair.Value != low && pair.Value != high && pair.Value != data)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            active.Add(left.Name, high);
            active.Add(right.Name, data);
            if (ReadVersionStore(
                found,
                names,
                active,
                token,
                width,
                true
            ) is not { } store
                || failed is not
                {
                    Guard: null, Patterns: [var pattern], Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [Expr.Literal constant] } effect, var returned]
                    }
                }
                || ReadEventRecord(pattern) is not { Count: 2, Fields.Count: 1 } rejected || rejected.Tag.Equals(store.Tag)
                || !TryResolveOrdinaryCallTarget(effect, out _) || rejected.Fields.Keys.Any(names.Contains)
                || rejected.Alias is not null && names.Contains(rejected.Alias.Name)
                || !ReturnsVersionPair(rejected, returned))
                return null;

            var arguments = new List<(int Index, int? Slot, Term? Value)>();
            for (int i = 0; i < query.Arguments.Count; i++)
            {
                if (query.Arguments[i] is Expr.Variable name && active.TryGetValue(name.Name, out int slot))
                    arguments.Add((i, slot, null));
                else if (query.Arguments[i] is Expr.Literal value)
                    arguments.Add((i, null, value.Value));
                else
                    return null;
            }

            return (at, failures, _) =>
            {
                int absent = Label();
                int wrong = Label();
                int bad = Label();
                int accepted = Label();
                int refused = Label();
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTagMatchTuple(1, (YRegisterTag, low), (YRegisterTag, high));
                ReloadOutgoingY(data, 0);
                at = EmitBranchCall(resolve, at);
                EmitProjectionTest(IsTuple, 0, absent);
                owner.Op(TestArity, LabelTag, wrong);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 3);
                EmitOwnedRecordHeap(report.Words, 1);
                SaveRequestField(0, 0, high);
                SaveRequestField(0, 2, data);
                PrepareContextualEffect(report, (YRegisterTag, high), (YRegisterTag, data));
                ClearDetailSlots(low);
                at = EmitBranchCall(report.Call, at);

                foreach (var arg in arguments.OrderBy(x => x.Index == 0 ? 3 : x.Index == 1 ? 2 : 1))
                {
                    if (arg.Slot is int slot)
                        ReloadOutgoingY(slot, arg.Index);
                    else
                        owner.EmitConstant(arg.Value!, arg.Index);
                }

                ClearDetailSlots(width);
                at = EmitBranchCall(query, at);
                SaveOutgoingX(0, width);
                EmitTupleArityGuard(0, 2, bad);
                owner.EmitTuplePart(0, 0, 0);
                EmitTagPair(
                    0,
                    store.Tag,
                    accepted,
                    rejected.Tag,
                    refused,
                    bad
                );
                Mark(accepted);
                store.Write(at);
                Mark(refused);
                EmitRangeTrim(width, 1);
                owner.EmitConstant(constant.Value, 0);
                EmitBranchCall(effect, at);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                Mark(absent);
                TestVersionLiteral(0, empty, wrong);
                EmitOwnedRecordHeap(info.Items.Count + 1 + 4, 0);
                owner.EmitTupleHeader(XRegisterTag, info.Items.Count);
                owner.LiteralOperand(detail.Value);
                foreach (int slot in details)
                    owner.Operand(YRegisterTag, slot);

                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(error.Value);
                owner.LiteralOperand(reason.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(width + 1);
                failures.Add(() =>
                {
                    Mark(bad);
                    owner.EmitLine(CaseSourceLocation(lookup) ?? location);
                    owner.Op(CaseEnd, YRegisterTag, width);
                    EmitBooleanCaseFailure(wrong, CaseSourceLocation(decision));
                });
            };

            static bool IndependentValues(params int[] values) => values.Distinct().Count() == values.Length;

            static bool ReturnsVersionPair(EventRecord row, Expr expression) =>
                expression is Expr.Variable alias && alias.Name == row.Alias?.Name
                || expression is Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable member] }
                    && tag.Value.Equals(row.Tag) && row.Fields.ContainsKey(member.Name);
        }
    }
}
