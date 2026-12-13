using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleRangeInput(
            int Source,
            string[] Arguments,
            Atom Tag,
            int Arity,
            Dictionary<string, int> Fields
        )
        {
            internal string Binding => Arguments[Source];
        }

        private bool TryEmitTupleCallRanges(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts()
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (TryEmitConstructedCapture(function))
            {
                return true;
            }

            if (function.Arity == 0 || owner.exportedFunctions.Contains((function.Name, function.Arity)))
            {
                return false;
            }

            if (function.Clauses is not [{ Guard: null } clause])
            {
                return function.Arity == 1 && TryEmitTupleRangeGuards(function);
            }

            if (ReadTupleRangeInput(clause) is not { } input)
            {
                return false;
            }

            var emit = ReadTupleRangeCalls(clause, input, null);
            if (emit is null && (function.Arity != 1 || input.Binding.Length == 0 || clause.Body is not Expr.Sequence)
                || !HasProvenRecordInput(
                    function,
                    input.Source,
                    input.Tag.Name,
                    input.Arity
                ))
            {
                return false;
            }

            if (emit is not null)
            {
                emit();

                return true;
            }

            return TryEmitProjectedCaseSplit(function, input, clause.Body);
        }

        private bool TryEmitConstructedCapture(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable binding, Value: var value },
                    Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 0 }] } fun] } tail
                ]
                    }
                } clause] || !HasUnconditionalParameters(clause)
                || binding.Name == VariableScopeNames.Wildcard
                || !TryResolveOrdinaryCallTarget(tail, out var target))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(variable => variable.Name).ToArray();
            Expr tuple = value is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : value;
            if (parameters.Contains(binding.Name) || tuple is not Expr.Tuple
                || ReadEntryConstructedArgument(tuple, 0, parameters) is not { } plan
                || ReadUsedEntryParameters(new Clause([.. clause.Patterns, binding], null, fun)) is not { } captures
                || !captures.SetEquals([binding.Name]))
            {
                return false;
            }

            owner.EmitClosureAllocation(plan.HeapWords + captures.Count, function.Arity, 1);
            EmitEntryConstruction(plan);
            EmitGeneralClosure(fun, heapChecked: true, captureRegisters: new Dictionary<string, int> { [binding.Name] = 0 });
            EmitRegisterTailTarget(tail with { Module = target }, 1);

            return true;
        }

        private static TupleRangeInput? ReadTupleRangeInput(Clause clause)
        {
            int source = -1;
            Atom? tag = null;
            int width = 0;
            var names = new HashSet<string>(StringComparer.Ordinal);
            var parameters = new string[clause.Patterns.Count];
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < clause.Patterns.Count; i++)
            {
                Pattern shape = clause.Patterns[i];
                if (shape is Pattern.Variable plain)
                {
                    if (plain.Name == VariableScopeNames.Wildcard || !names.Add(plain.Name))
                    {
                        return null;
                    }
                    parameters[i] = plain.Name;
                    continue;
                }

                parameters[i] = string.Empty;
                if (shape is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var binding, out shape)
                        || binding.Name == VariableScopeNames.Wildcard || !names.Add(binding.Name))
                    {
                        return null;
                    }
                    parameters[i] = binding.Name;
                }

                if (source >= 0 || shape is not Pattern.Tuple tuple || !HasTupleTag(tuple, out tag))
                {
                    return null;
                }

                source = i;
                width = tuple.Items.Count;
                for (int field = 1; field < width; field++)
                {
                    if (tuple.Items[field] is not Pattern.Variable member)
                    {
                        return null;
                    }

                    if (member.Name == VariableScopeNames.Wildcard)
                    {
                        continue;
                    }

                    if (!names.Add(member.Name))
                    {
                        return null;
                    }
                    fields.Add(member.Name, field);
                }
            }

            return tag is null || fields.Count == 0 ? null : new(
                source,
                parameters,
                tag,
                width,
                fields
            );
        }

        private bool TryEmitTupleRangeGuards(FunctionDefinition function)
        {
            if (function.Clauses.Count < 2 || ReadTupleRangeInput(function.Clauses[0]) is not { } first)
            {
                return false;
            }

            var groups = new List<(List<Atom> Keys, Action Emit)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int? position = null;
            foreach (Clause clause in function.Clauses)
            {
                if (clause.Guard is null || ReadTupleRangeInput(clause) is not { } input
                    || !first.Tag.Equals(input.Tag) || first.Arity != input.Arity)
                {
                    return false;
                }

                var keys = new List<Atom>();
                string? selector = input.Fields.Keys.FirstOrDefault(name =>
                {
                    keys.Clear();

                    return ReadAtomGuardKeys(clause.Guard, name, keys) && keys.Count > 0;
                });
                if (selector is null || (position ??= input.Fields[selector]) != input.Fields[selector]
                    || !keys.All(key => seen.Add(key.Name))
                    || ReadTupleRangeCalls(clause, input, selector) is not { } emit)
                {
                    return false;
                }

                groups.Add((keys, emit));
            }

            if (seen.Count < 3 || position is not int field)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            // Keep the shape check until closure creation and all local call edges have been checked.
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                first.Tag,
                first.Arity
            );
            owner.EmitTuplePart(0, field, 1);
            var labels = groups.Select(_ => Label()).ToArray();
            owner.EmitMembershipSelect(
                1,
                failure,
                groups.SelectMany((group, index) => group.Keys.Select(key => (Key: key, Label: labels[index])))
                    .OrderBy(pair => pair.Key, AtomDispatchOrder).Select(pair => ((Term)pair.Key, pair.Label))
            );
            for (int index = 0; index < groups.Count; index++)
            {
                Mark(labels[index]);
                groups[index].Emit();
            }

            return true;
        }

        private static Expr[] RangeExpressions(Expr body) =>
            body is Expr.Sequence sequence
                ? sequence.Items.Where((item, index) => index == sequence.Items.Count - 1 || item is not Expr.Literal).ToArray()
                : [body];

        private void EmitRangeProjection(int register, int field, int slot)
        {
            owner.Op(GetTupleElement, XRegisterTag, register);
            owner.Operand(BeamWire.UnsignedTag, field);
            owner.Operand(YRegisterTag, slot);
        }

        private Action? ReadTupleRangeCalls(Clause clause, TupleRangeInput input, string? selector)
        {
            Expr[] expressions = RangeExpressions(clause.Body);
            if (expressions.Length == 0 || expressions[^1] is not Expr.Call)
            {
                return null;
            }

            var calls = new List<Expr.Call>();
            var results = new List<string?>();
            var names = input.Arguments.Concat(input.Fields.Keys).ToHashSet(StringComparer.Ordinal);
            var uses = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            for (int i = 0; i < expressions.Length; i++)
            {
                var expression = expressions[i];
                string? result = null;
                if (expression is Expr.Match { Pattern: Pattern.Variable variable, Value: var value })
                {
                    result = variable.Name;
                    expression = value;
                }
                if (expression is not Expr.Call call || call.Arguments.Count >= FirstReservedXRegister)
                {
                    return null;
                }
                foreach (var argument in call.Arguments)
                {
                    if (argument is not Expr.Variable actual || !names.Contains(actual.Name))
                    {
                        return null;
                    }
                    if (!uses.TryGetValue(actual.Name, out var points))
                    {
                        uses.Add(actual.Name, points = []);
                    }
                    points.Add(i);
                }
                if (result is not null && (result == VariableScopeNames.Wildcard || !names.Add(result)))
                {
                    return null;
                }
                calls.Add(call);
                results.Add(result);
            }

            // Until an intermediate result must span another call it lives in X0.
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i] is string result && uses.TryGetValue(result, out var reads) && reads[^1] > i + 1)
                {
                    return null;
                }
            }

            int First(string name) => uses.TryGetValue(name, out var sites) ? sites[0] : -1;

            int Last(string name) => uses.TryGetValue(name, out var sites) ? sites[^1] : -1;

            string tuple = input.Binding;
            string[] projections = input.Fields.Keys.Where(name => name != selector && First(name) >= 0)
                .OrderBy(name => input.Fields[name]).ToArray();
            int tupleEnd = Math.Max(Last(tuple), projections.Select(First).DefaultIfEmpty(-1).Max());

            int End(string name) => name == tuple ? tupleEnd : Last(name);

            if (selector is null && (calls.Count == 1
                    ? input.Arguments.Length != 1 || projections.Length < 2 || Last(tuple) >= 0
                    : !projections.Any(name => First(name) > 0))
                || selector is not null && Last(selector) > 0
                || projections.Any(name => First(name) > 0 && Last(name) != First(name)))
            {
                return null;
            }

            string[] saved = input.Arguments.Where(name => End(name) > 0)
                .Concat(projections.Where(name => First(name) == 0 && Last(name) > 0)).Reverse().ToArray();
            string[] registers = selector is null ? input.Arguments.ToArray() : [tuple, selector];
            var stages = new List<Action>();
            if (calls.Count > 1)
            {
                int size = saved.Length;
                int live = registers.Length;
                stages.Add(() => EmitFrameAllocation(live, size));
                // Save inputs before projecting. All remaining slots are defined before the first call.
                for (int index = size - 1; index >= 0; index--)
                {
                    int x = Array.IndexOf(registers, saved[index]);
                    if (x >= 0)
                    {
                        int y = index;
                        stages.Add(() => owner.MoveRegister(
                            XRegisterTag,
                            x,
                            YRegisterTag,
                            y
                        ));
                    }
                }
            }

            for (int i = 0; i < calls.Count; i++)
            {
                if (i > 0)
                {
                    registers = results[i - 1] is string previous && Last(previous) == i ? [previous] : [];
                }

                var loads = projections.Where(name => First(name) == i).ToArray();
                foreach (string name in loads)
                {
                    int field = input.Fields[name];
                    int source = Array.IndexOf(registers, tuple);
                    int slot = Array.IndexOf(saved, name);
                    if (slot >= 0)
                    {
                        if (source < 0)
                        {
                            return null;
                        }
                        stages.Add(() => EmitRangeProjection(source, field, slot));
                        continue;
                    }

                    int from = source >= 0 ? source : Array.IndexOf(saved, tuple);
                    if (from < 0)
                    {
                        return null;
                    }
                    bool reuse = source >= 0 && (Array.IndexOf(saved, tuple) >= 0
                        || name == loads[^1] && Last(tuple) < i);
                    int output = reuse ? source : registers.Length;
                    if (output >= FirstReservedXRegister)
                    {
                        return null;
                    }
                    if (!reuse)
                    {
                        Array.Resize(ref registers, output + 1);
                    }
                    registers[output] = name;
                    stages.Add(() => owner.EmitTuplePart(
                        from,
                        field,
                        output,
                        source >= 0 ? XRegisterTag : YRegisterTag
                    ));
                }

                if (ReadEntryCall(calls[i], registers, saved) is not { } plan)
                {
                    return null;
                }
                stages.Add(() => owner.EmitOrderedTailMoves(plan.Moves, plan.Constants, plan.SavedInputs));
                int frame = saved.Length;
                var previousLine = i == 0 ? location : CallLocation(calls[i - 1], location);
                if (i == calls.Count - 1)
                {
                    if (i == 0)
                    {
                        stages.Add(() => EmitRegisterTailTarget(plan.Call with { Module = plan.Module }, plan.Call.Arguments.Count));
                    }
                    else
                    {
                        stages.Add(() => EmitPreparedFrameTail(plan, previousLine, frame));
                    }
                    break;
                }

                if (i > 0)
                {
                    // Compact a live low slot into an expired high slot before dropping the dead prefix.
                    var retained = saved.Where(name => End(name) > i).ToArray();
                    int removed = frame - retained.Length;
                    if (removed > 0)
                    {
                        if (retained.Length != 1)
                        {
                            return null;
                        }
                        int source = Array.IndexOf(saved, retained[0]);
                        if (source != frame - 1)
                        {
                            stages.Add(() => owner.MoveRegister(
                                YRegisterTag,
                                source,
                                YRegisterTag,
                                frame - 1
                            ));
                        }
                        stages.Add(() => EmitRangeTrim(removed, retained.Length));
                        saved = retained;
                    }
                }

                stages.Add(() => EmitEntryCall(plan with { Moves = [], Constants = [], SavedInputs = null }, previousLine));
            }

            return () =>
            {
                foreach (Action emit in stages)
                {
                    emit();
                }
            };
        }


        private bool ProveTupleAtomField(FunctionDefinition function, TupleRangeInput input, int position)
        {
            var active = new HashSet<(string Name, int Arity)>();

            return Prove(function);

            bool Prove(FunctionDefinition target)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)) || !active.Add((target.Name, target.Arity)))
                {
                    return false;
                }

                bool proven = HasOnlyLocalCalls(
                    target,
                    1,
                    (caller, invocation) =>
                {
                    if (caller.Arity != 1 || invocation.Arguments is not [Expr.Variable actual]
                        || caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, invocation)) is not { } clause
                        || ReadTupleRangeInput(clause) is not { } source || source.Binding != actual.Name
                        || !input.Tag.Equals(source.Tag) || source.Arity != input.Arity)
                    {
                        return false;
                    }

                    if (clause.Guard is null)
                    {
                        return Prove(caller);
                    }

                    var keys = new List<Atom>();

                    return source.Fields.Any(pair => pair.Value == position
                        && ReadAtomGuardKeys(clause.Guard, pair.Key, keys) && keys.Count != 0);
                }
                );
                active.Remove((target.Name, target.Arity));

                return proven;
            }
        }

        private sealed record TupleDecisionArm(
            EntryCall Probe,
            Atom Success,
            Atom Identity,
            EntryCall Transform,
            EntryCall Tail
        );

        private TupleDecisionArm? ReadTupleDecisionArm(Expr.Case decision, HashSet<string> live, string binding)
        {
            if (decision.Value is not Expr.Call { Arguments: [Expr.Variable root] } probe
                || root.Name != binding || ReadEntryCall(probe, [binding]) is not { } probePlan
                || decision.Clauses is not [
                {
                    Patterns: [Pattern.Tuple
                    {
                        Items: [
                            Pattern.Literal { Value: Atom success }, Pattern.Variable first, Pattern.Variable carry
                        ]
                    }], Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable transformed, Value: Expr.Call transform },
                            Expr.Call tail
                        ]
                    }
                },
                { Patterns: [AliasPattern identity], Guard: null, Body: Expr.Variable returned }
                ]
                || !DistinctBindings(first, carry, transformed)
                || live.Contains(first.Name) || live.Contains(carry.Name) || live.Contains(transformed.Name)
                || !TryReadPatternAlias(identity, out var alias, out var shape)
                || alias.Name == VariableScopeNames.Wildcard || returned.Name != alias.Name || live.Contains(alias.Name)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom unchanged }, Pattern.Variable ignored] }
                || live.Contains(ignored.Name) || ignored.Name == alias.Name
                || transform.Arguments is not [Expr.Variable value, Expr.Variable context]
                || value.Name != first.Name || context.Name != binding
                || tail.Arguments is not [Expr.Variable result, Expr.Variable forwarded]
                || result.Name != transformed.Name || forwarded.Name != carry.Name
                || ReadEntryCall(transform, [first.Name, binding]) is not { } transformPlan
                || ReadEntryCall(tail, [transformed.Name, carry.Name]) is not { } tailPlan)
            {
                return null;
            }

            return new(
                probePlan,
                success,
                unchanged,
                transformPlan,
                tailPlan
            );
        }

        private bool TryEmitProjectedCaseSplit(FunctionDefinition function, TupleRangeInput input, Expr body)
        {
            if (function.Arity != 1 || input.Binding.Length == 0 || RangeExpressions(body) is not [
                Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call first },
                Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    { Patterns: [Pattern.Literal { Value: Atom key }], Guard: null, Body: Expr.Case tupleCase },
                    { Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Guard: null, Body: var other }
                ]
                }
            ] || result.Name == VariableScopeNames.Wildcard || result.Name == input.Binding || input.Fields.ContainsKey(result.Name)
                || first.Arguments is not [Expr.Variable firstKey, Expr.Variable argument]
                || firstKey.Name != selector.Name || !input.Fields.TryGetValue(selector.Name, out int keyField)
                || !input.Fields.TryGetValue(argument.Name, out int valueField) || keyField >= valueField
                || ReadEntryCall(first, [selector.Name, argument.Name]) is not { } firstPlan
                || RangeExpressions(other) is not [
                    Expr.Match { Pattern: Pattern.Variable checkedValue, Value: Expr.Call again } check,
                    Expr.Case { Value: Expr.Variable dispatch } tails
                ] || checkedValue.Name != result.Name || dispatch.Name != selector.Name
                || again.Arguments is not [Expr.Variable secondKey, Expr.Variable secondArg]
                || secondKey.Name != selector.Name || secondArg.Name != argument.Name
                || ReadEntryCall(again, [selector.Name, argument.Name]) is not { } repeatPlan
                || tails.Clauses.Count < 3)
            {
                return false;
            }

            var live = input.Fields.Keys.Append(input.Binding).Append(result.Name).ToHashSet(StringComparer.Ordinal);
            if (ReadTupleDecisionArm(tupleCase, live, input.Binding) is not { } arm)
            {
                return false;
            }

            int? shared = null;
            var groups = new Dictionary<Atom, EntryCall>();
            foreach (Clause branch in tails.Clauses)
            {
                if (branch is not
                    {
                        Patterns: [Pattern.Literal { Value: Atom atom }], Guard: null,
                        Body: Expr.Call { Arguments: [Expr.Variable supplied, Expr.Variable field] } tail
                    } || atom.Equals(key) || supplied.Name != result.Name
                    || !input.Fields.TryGetValue(field.Name, out int position) || position == keyField || position == valueField
                    || (shared ??= position) != position || ReadEntryCall(tail, [result.Name, field.Name]) is not { } plan
                    || !groups.TryAdd(atom, plan))
                {
                    return false;
                }
            }
            if (shared is not int sharedField || !ProveTupleAtomField(function, input, keyField))
            {
                return false;
            }

            int success = Label();
            int identity = Label();
            int fallback = Label();
            var alternatives = groups.OrderByDescending(pair => pair.Key, AtomDispatchOrder)
                .Select(pair => (Key: pair.Key, Plan: pair.Value, Label: Label())).ToArray();
            int invalidTuple = Label();
            int unknown = Label();
            int mismatch = Label();

            // First call's normal successor needs the root, both arguments, and its returned value.
            string[] saved = [result.Name, argument.Name, selector.Name, input.Binding];
            int size = saved.Length;
            int rootSlot = Array.IndexOf(saved, input.Binding);
            int selectorSlot = Array.IndexOf(saved, selector.Name);
            int argumentSlot = Array.IndexOf(saved, argument.Name);
            int resultSlot = Array.IndexOf(saved, result.Name);
            EmitGeneralFrame(function.Arity, initializedByMoves: size - 1, slots: size);
            owner.MoveRegister(
                XRegisterTag,
                input.Source,
                YRegisterTag,
                rootSlot
            );
            EmitRangeProjection(input.Source, keyField, selectorSlot);
            EmitRangeProjection(input.Source, valueField, argumentSlot);
            List<(int Destination, int Source)> loads = [(0, selectorSlot), (1, argumentSlot)];
            owner.EmitOrderedTailMoves([], [], loads);
            EmitEntryCall(firstPlan);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                resultSlot
            );
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.EmitTypedRegister(selectorSlot, AtomTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(key);

            // Only the unmodified tuple is live in the first arm. Keep X0 for case_clause through the tag test.
            EmitFrameInitialization(0, rootSlot);
            owner.MoveToX0(YRegisterTag, rootSlot);
            EmitEntryCall(arm.Probe, CallLocation(first, location));
            owner.EmitTupleArityDispatch(invalidTuple, [(2, identity), (3, success)]);
            Mark(success);
            owner.EmitTuplePart(0, 0, 1);
            int carrySlot = rootSlot - 1;
            EmitRangeProjection(0, 2, carrySlot);
            owner.EmitAtomTest(1, arm.Success.Name, invalidTuple);
            owner.EmitTuplePart(0, 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                rootSlot,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                carrySlot,
                YRegisterTag,
                rootSlot
            );
            EmitRangeTrim(rootSlot, 1);
            EmitEntryCall(arm.Transform, CallLocation(arm.Probe.Call, location));
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitPreparedFrameTail(arm.Tail, CallLocation(arm.Transform.Call, location), 1);

            Mark(identity);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, arm.Identity.Name, invalidTuple);
            owner.EmitFrameReturn(size);

            // A subsequent match of a bound variable is an equality check, even for identical calls.
            Mark(fallback);
            owner.EmitOrderedTailMoves(
                [],
                [],
                loads,
                expiredSlots: [argumentSlot]
            );
            EmitEntryCall(repeatPlan, CallLocation(first, location));
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, resultSlot);
            owner.EmitTuplePart(
                rootSlot,
                sharedField,
                0,
                YRegisterTag
            );
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(selectorSlot, AtomTypeBits, registerTag: YRegisterTag);
            owner.EmitMembershipSelectTable(unknown, alternatives.Reverse().Select(item => ((Term)item.Key, item.Label)).ToArray());
            foreach (var item in alternatives)
            {
                Mark(item.Label);
                owner.EmitOrderedTailMoves([(1, 0)], [], [(0, resultSlot)]);
                EmitPreparedFrameTail(item.Plan, CallLocation(again, location), size);
            }

            Mark(invalidTuple);
            EmitCaseEnd(CaseSourceLocation(tupleCase));
            Mark(unknown);
            if (CaseSourceLocation(tails) is { } caseLine)
            {
                owner.EmitLine(caseLine);
            }
            owner.Op(CaseEnd, YRegisterTag, selectorSlot);
            Mark(mismatch);
            owner.EmitLine(check.SourceLine == 0 ? CallLocation(again, location)
                : new(check.PreprocessorFile ?? location.File, check.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
