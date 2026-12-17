using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedTerminalBucket(
            Atom NestedTag,
            int Arity,
            Term Sentinel,
            int SentinelRegister,
            (int Index, int Register)[] Fields,
            TerminalCaseBranch Exact,
            TerminalCaseBranch Constructor,
            TerminalCaseBranch Fallback,
            BeamFramePlan Frames
        );

        private sealed record FlatTerminalBucket(TerminalCaseBranch Body, bool RequiresFrame, int[] PublishedFields);

        private sealed record TerminalTupleBucket(Term Key, FlatTerminalBucket? Flat, NestedTerminalBucket? Nested);

        // Once the arity is known, split disjoint tags before placing any
        // frame. Keep the two projections live only in arms that consume them.
        private bool TryEmitProjectedProducts(Dictionary<Term, List<Clause>> groups, int failure)
        {
            var plans = new List<(Atom Key, Action Body)>();
            bool mapped = false;
            foreach (var (key, rows) in groups)
            {
                if (key is not Atom tag)
                {
                    return false;
                }

                if (rows is [var flat] && ReadFlatTerminalBucket(flat, 0) is { } terminal)
                {
                    plans.Add((tag, () => EmitTerminalCaseArm(terminal.Body, terminal.RequiresFrame)));
                    continue;
                }

                if (rows is [var row] && ReadMappedProduct(row) is { } single)
                {
                    plans.Add((tag, single));
                    mapped = true;
                    continue;
                }

                if (rows is not [var checkedRow, var plain] || PlanCheckedProducts(checkedRow, plain) is not { } pair)
                {
                    return false;
                }

                plans.Add((tag, pair));
            }

            if (!mapped || plans.Count < 2)
            {
                return false;
            }

            plans.Sort((a, b) => TermOrder.Compare(a.Key, b.Key, exact: true));
            var labels = plans.Select(_ => Label()).Reverse().ToArray();
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(0, 1, 4);
            owner.EmitTuplePart(0, 2, 5);
            owner.EmitMembershipSelect(3, failure, plans.Select((plan, index) => ((Term)plan.Key, labels[index])));
            for (int index = plans.Count - 1; index >= 0; index--)
            {
                Mark(labels[index]);
                plans[index].Body();
            }

            return true;
        }

        private Action? ReadMappedProduct(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                Erlang.Pattern.Tuple { Items: [_, var first, Erlang.Pattern.Variable data] }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var result] }
                }
                || !DistinctBindings(data, a, b))
            {
                return null;
            }

            Expr.Call? prefix = null;
            if (result is Expr.List { Items: [Expr.Call head], Tail: Expr.Call tail })
            {
                if (first is not Erlang.Pattern.Variable input || !DistinctBindings(
                    input,
                    data,
                    a,
                    b
                )
                    || !MatchesVariables(
                        head.Arguments,
                        input,
                        a,
                        b
                    ) || !BindColumnCall(ref head))
                {
                    return null;
                }

                prefix = head;
                result = tail;
            }
            else if (!IsEffectWildcard(first))
            {
                return null;
            }

            if (result is not Expr.Call { Arguments: [Expr.FunctionReference reference, ..] } call
                || !MatchesVariables(
                    call.Arguments.Skip(1).ToArray(),
                    data,
                    a,
                    b
                )
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !BindColumnCall(ref call))
            {
                return null;
            }

            return () =>
            {
                var at = location;
                if (prefix is null)
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
                    owner.EmitClosureHeap(0, 6, 1);
                    owner.EmitDeclaredFunctionReference(reference, entry, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        3
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        5,
                        XRegisterTag,
                        1
                    );
                }
                else
                {
                    EmitSavedProductFields(false);
                    at = EmitBranchCall(prefix, at);
                    owner.EmitClosureAllocation(0, 1, 1);
                    owner.EmitDeclaredFunctionReference(reference, entry, 1);
                    ReloadOutgoingY(0, 4);
                    ReloadOutgoingY(2, 2);
                    SaveOutgoingX(0, 2);
                    ReloadOutgoingY(1, 3);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                    EmitRangeTrim(2, 1);
                }

                EmitBranchCall(call, at);
                EmitProjectedProductResult(
                    tag,
                    prefix is not null,
                    false,
                    null
                );
            };
        }

        private Action? PlanCheckedProducts(Clause checkedRow, Clause plain)
        {
            if (checkedRow is not
                {
                    Guard: null, Patterns: [
                Erlang.Pattern.Tuple { Items: [_, AliasPattern alias, Erlang.Pattern.Variable tail] }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.List { Items: [Expr.Call left, Expr.Call right], Tail: null }] }
                }
                || !TryReadPatternAlias(alias, out var item, out var shape)
                || shape is not Erlang.Pattern.Tuple nested || !HasTupleTag(nested, out var discriminator)
                || !nested.Items.Skip(1).All(IsEffectWildcard) || !DistinctBindings(
                    item,
                    tail,
                    a,
                    b
                )
                || !MatchesVariables(
                    left.Arguments,
                    item,
                    a,
                    b
                ) || !MatchesVariables(
                    right.Arguments,
                    tail,
                    a,
                    b
                )
                || !BindColumnCall(ref left) || !BindColumnCall(ref right)
                || plain is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] }, Erlang.Pattern.Variable c, Erlang.Pattern.Variable d],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom other },
                        Expr.List { Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Call decorate] }], Tail: null },
                        Expr.List { Items: [Expr.Call first, Expr.Call second], Tail: null }]
                    }
                }
                || !DistinctBindings(
                    x,
                    y,
                    c,
                    d
                ) || !MatchesVariables(decorate.Arguments, x)
                || !MatchesVariables(
                    first.Arguments,
                    x,
                    c,
                    d
                ) || !MatchesVariables(
                    second.Arguments,
                    y,
                    c,
                    d
                )
                || !BindColumnCall(ref decorate) || !BindColumnCall(ref first) || !BindColumnCall(ref second))
            {
                return null;
            }

            return () =>
            {
                int fallback = Label();
                owner.EmitRecordTest(
                    fallback,
                    XRegisterTag,
                    4,
                    discriminator,
                    nested.Items.Count
                );
                EmitSavedProductFields(false);
                var at = EmitBranchCall(left, location);
                EmitRemainingProductCall(right, at, false);
                EmitProjectedProductResult(
                    tag,
                    true,
                    true,
                    null
                );

                Mark(fallback);
                EmitSavedProductFields(true);
                at = EmitBranchCall(decorate, location);
                ReloadOutgoingY(0, 3);
                ReloadOutgoingY(3, 1);
                SaveOutgoingX(0, 0);
                ReloadOutgoingY(2, 2);
                owner.MoveToX0(XRegisterTag, 3);
                at = EmitBranchCall(first, at);
                EmitRemainingProductCall(second, at, true);
                EmitProjectedProductResult(
                    other,
                    true,
                    true,
                    label
                );
            };
        }

        private void EmitSavedProductFields(bool retainInput)
        {
            int offset = retainInput ? 1 : 0;
            EmitFrameAllocation(6, 3 + offset);
            if (retainInput)
            {
                SaveOutgoingX(4, 0);
            }

            SaveOutgoingX(5, offset);
            SaveOutgoingX(2, offset + 1);
            SaveOutgoingX(1, offset + 2);
            owner.MoveToX0(XRegisterTag, 4);
        }

        private void EmitRemainingProductCall(Expr.Call call, BeamSourceLocation at, bool savedPrefix)
        {
            int offset = savedPrefix ? 1 : 0;
            ReloadOutgoingY(offset, 3);
            ReloadOutgoingY(offset + 2, 1);
            SaveOutgoingX(0, offset + 2);
            ReloadOutgoingY(offset + 1, 2);
            if (savedPrefix)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
            }

            EmitRangeTrim(2, offset + 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(call, at);
        }

        private void EmitProjectedProductResult(
            Atom tag,
            bool cons,
            bool singleton,
            Atom? label
        )
        {
            int prefix = label is null ? 0 : 1;
            int words = 3 + (cons ? ConsHeapWords : 0) + (singleton ? ConsHeapWords : 0)
                + prefix * (1 + 3 + ConsHeapWords);
            EmitOwnedRecordHeap(words, 1);
            if (label is not null)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(label);
                owner.Operand(YRegisterTag, 0);
                owner.Op(PutList, XRegisterTag, 1);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 1);
            }

            if (singleton)
            {
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 0);
            }

            if (cons)
            {
                owner.Op(PutList, YRegisterTag, prefix);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 2 + prefix);
            owner.LiteralOperand(tag);
            if (label is not null)
            {
                owner.Operand(XRegisterTag, 1);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(cons ? 1 + prefix : 0);
        }

        private sealed record ProductCallStep(
            int Field,
            Expr.Call Call,
            Expr.FunctionReference? Reference,
            int Entry,
            Atom? Wrapper
        );

        private sealed record ProductCallPlan(
            Atom Result,
            ProductCallStep[] Steps,
            bool Append,
            Atom? Attribute,
            int SavedField,
            int TestField,
            Atom? Test
        );

        private ProductCallPlan? ReadProductChain(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple row, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, .., Expr.List list] } body
                }
                || !DistinctBindings(a, b) || body.Items.Count > 3 || list.Items.Count == 0)
            {
                return null;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            int testField = 0;
            Atom? test = null;
            for (int i = 1; i < row.Items.Count; i++)
            {
                if (IsEffectWildcard(row.Items[i]))
                {
                    continue;
                }

                if (row.Items[i] is Erlang.Pattern.Literal { Value: Atom literal } && test is null)
                {
                    test = literal;
                    testField = i;
                    continue;
                }

                if (row.Items[i] is not Erlang.Pattern.Variable parameter || !DistinctBindings(a, b, parameter)
                    || !fields.TryAdd(parameter.Name, i))
                {
                    return null;
                }
            }

            Atom? attribute = null;
            int saved = 0;
            if (body.Items.Count == 3)
            {
                if (body.Items[1] is not Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom name }, Expr.Variable value]
                        }], Tail: null
                    }
                    || !fields.Remove(value.Name, out saved))
                {
                    return null;
                }

                attribute = name;
            }

            // Evaluate the elements left to right, then the optional list
            // tail. Only the pure products surrounding call results can sink.
            var steps = new List<ProductCallStep>();
            var expressions = list.Items.ToList();
            if (list.Tail is not null)
            {
                expressions.Add(list.Tail);
            }

            foreach (var expression in expressions)
            {
                Atom? wrapper = null;
                Expr operand = expression;
                if (expression is Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, var value] }
                    && !ReferenceEquals(expression, list.Tail))
                {
                    wrapper = key;
                    operand = value;
                }

                if (operand is not Expr.Call call || !BindColumnCall(ref call))
                {
                    return null;
                }

                var reference = call.Arguments.FirstOrDefault() as Expr.FunctionReference;
                int entry = 0;
                if (reference is not null && !entries.TryGetValue((reference.Name, reference.Arity), out entry))
                {
                    return null;
                }

                if (call.Arguments.Skip(reference is null ? 0 : 1).ToArray() is not
                    [Expr.Variable source, Expr.Variable left, Expr.Variable right]
                    || left.Name != a.Name || right.Name != b.Name || !fields.Remove(source.Name, out int field))
                {
                    return null;
                }

                steps.Add(new ProductCallStep(
                    field,
                    call,
                    reference,
                    entry,
                    wrapper
                ));
            }

            int retained = steps.Count - 1 + (attribute is null ? 0 : 1);
            if (fields.Count != 0 || steps.Count < 2 || retained > 3)
            {
                return null;
            }

            return new ProductCallPlan(
                result,
                steps.ToArray(),
                list.Tail is not null,
                attribute,
                saved,
                testField,
                test
            );
        }

        private bool TryEmitProductChains(Dictionary<Term, List<Clause>> groups, int width, int failure)
        {
            var plans = new SortedDictionary<Atom, ProductCallPlan[]>(Comparer<Atom>.Create(
                (a, b) => TermOrder.Compare(a, b, exact: true)));
            var demand = new Dictionary<int, int>();
            foreach (var (key, rows) in groups)
            {
                if (key is not Atom tag)
                {
                    return false;
                }

                var bucket = new List<ProductCallPlan>();
                var reads = new HashSet<int>();
                foreach (var clause in rows)
                {
                    if (ReadProductChain(clause) is not { } plan)
                    {
                        return false;
                    }

                    bucket.Add(plan);
                    reads.UnionWith(plan.Steps.Select(step => step.Field));
                    reads.Add(plan.SavedField);
                    reads.Add(plan.TestField);
                }

                if (bucket is not ([{ Test: null }] or [{ Test: not null }, { Test: null }]))
                {
                    return false;
                }

                foreach (int field in reads.Where(field => field != 0))
                {
                    demand[field] = demand.GetValueOrDefault(field) + 1;
                }

                plans.Add(tag, bucket.ToArray());
            }

            if (plans.Count < 2 || !plans.Values.Any(bucket => bucket.Length > 1)
                || !plans.Values.SelectMany(bucket => bucket).Any(plan => plan.Steps.Any(step => step.Reference is not null)))
            {
                return false;
            }

            int[] early = demand.Where(item => item.Value > 1).Select(item => item.Key).Order().ToArray();
            if (early.Length < width - 2 || early.Length + 4 >= FirstReservedXRegister)
            {
                return false;
            }

            var registers = early.Select((field, index) => (field, register: index + 4))
                .ToDictionary(pair => pair.field, pair => pair.register);
            int late = demand.Keys.SingleOrDefault(field => !registers.ContainsKey(field));
            if (late != 0)
            {
                registers.Add(late, 0);
            }

            var labels = plans.Reverse().ToDictionary(pair => pair.Key, _ => Label());
            owner.EmitTuplePart(0, 0, 3);
            foreach (int field in early)
            {
                owner.EmitTuplePart(0, field, registers[field]);
            }

            owner.EmitMembershipSelect(3, failure, plans.Select(pair => ((Term)pair.Key, labels[pair.Key])));
            foreach (var (tag, bucket) in plans.Reverse())
            {
                Mark(labels[tag]);
                if (late != 0 && bucket.Any(plan => plan.TestField == late || plan.SavedField == late
                    || plan.Steps.Any(step => step.Field == late)))
                {
                    owner.EmitTuplePart(0, late, 0);
                }

                if (bucket[0].Test is { } test)
                {
                    int retry = Label();
                    owner.EmitAtomTest(registers[bucket[0].TestField], test.Name, retry);
                    EmitProductChain(bucket[0], registers, early.Length + 4);
                    Mark(retry);
                }

                EmitProductChain(bucket[^1], registers, early.Length + 4);
            }

            return true;
        }

        private void EmitProductChain(ProductCallPlan plan, Dictionary<int, int> registers, int live)
        {
            var steps = plan.Steps;
            int offset = plan.Attribute is null ? 0 : 1;
            int kept = steps.Length - 1 + offset;
            int frame = kept + 2;
            var first = steps[0];
            if (first.Reference is null)
            {
                EmitFrameAllocation(live, frame);
            }
            else
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, frame);
                owner.EmitClosureHeap(0, live, 1);
            }

            if (offset != 0)
            {
                SaveOutgoingX(registers[plan.SavedField], 0);
            }

            for (int i = 1; i < steps.Length; i++)
            {
                SaveOutgoingX(registers[steps[i].Field], i - 1 + offset);
            }
            SaveOutgoingX(2, kept);
            SaveOutgoingX(1, kept + 1);
            int source = registers[first.Field];
            if (first.Reference is not null)
            {
                if (source == 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        4
                    );
                    source = 4;
                }

                owner.EmitDeclaredFunctionReference(first.Reference, first.Entry, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    source,
                    XRegisterTag,
                    1
                );
            }
            else if (source != 0)
            {
                owner.MoveToX0(XRegisterTag, source);
            }

            var at = EmitBranchCall(first.Call, location);
            for (int i = 1; i < steps.Length; i++)
            {
                var step = steps[i];
                bool last = i == steps.Length - 1;
                int shift = step.Reference is null ? 0 : 1;
                if (step.Reference is not null)
                {
                    owner.EmitClosureAllocation(0, 1, 1);
                    owner.EmitDeclaredFunctionReference(step.Reference, step.Entry, 1);
                }

                int slot = i - 1 + offset;
                ReloadOutgoingY(slot, 3 + shift);
                ReloadOutgoingY(kept + 1, 1 + shift);
                SaveOutgoingX(0, last ? kept + 1 : slot);
                ReloadOutgoingY(kept, 2 + shift);
                if (shift != 0)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                }

                // Reuse dead argument slots from the high end. The final
                // two incoming parameters die together at the last call.
                if (last)
                {
                    for (int old = 0; old < kept - 1; old++)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            old,
                            YRegisterTag,
                            kept - old
                        );
                    }
                    EmitRangeTrim(2, kept);
                }

                if (shift == 0)
                {
                    owner.MoveToX0(XRegisterTag, 3);
                }

                at = EmitBranchCall(step.Call, at);
            }

            EmitProductChainResult(plan, kept);
        }

        private void EmitProductChainResult(ProductCallPlan plan, int kept)
        {
            int prefix = plan.Attribute is null ? 0 : 1;
            int count = plan.Steps.Length - (plan.Append ? 1 : 0);
            int words = 3 + prefix + count * ConsHeapWords + prefix * (3 + ConsHeapWords)
                + plan.Steps.Count(step => step.Wrapper is not null) * 3;
            EmitOwnedRecordHeap(words, 1);

            int Slot(int original) => original == kept - 1 ? original : kept - 2 - original;

            if (plan.Attribute is { } attribute)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(attribute);
                owner.Operand(YRegisterTag, Slot(0));
                owner.Op(PutList, XRegisterTag, 1);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 1);
            }

            for (int i = count - 1; i >= 0; i--)
            {
                bool last = i == plan.Steps.Length - 1;
                int kind = last ? XRegisterTag : YRegisterTag;
                int reg = last ? 0 : Slot(i + prefix);
                if (plan.Steps[i].Wrapper is { } tag)
                {
                    int target = last ? 0 : 1 + prefix;
                    owner.EmitTupleHeader(XRegisterTag, 2, target);
                    owner.LiteralOperand(tag);
                    owner.Operand(kind, reg);
                    kind = XRegisterTag;
                    reg = target;
                }

                owner.Op(PutList, kind, reg);
                if (last)
                {
                    owner.LiteralOperand(Nil.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 2 + prefix);
            owner.LiteralOperand(plan.Result);
            if (prefix != 0)
            {
                owner.Operand(XRegisterTag, 1);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(kept);
        }

        private bool TryEmitTerminalTupleBuckets(
            Clause[] clauses,
            int input,
            int noMatch,
            out Clause[] residual
        )
        {
            residual = clauses;
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || clauses is not [var firstClause, ..] || EntryShape(firstClause.Patterns[input]) is not Pattern.Tuple first
                || clauses[0].Patterns.Count + first.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var groups = new Dictionary<Term, List<Clause>>();
            foreach (Clause clause in clauses)
            {
                if (EntryShape(clause.Patterns[input]) is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom or Integer } selected, ..] })
                {
                    // A variable or overlapping row is the start of a new ordered
                    // partition. Only the concrete prefix can be dispatched early.
                    break;
                }

                Term key = selected.Value;
                if (!groups.TryGetValue(key, out var rows))
                {
                    rows = [];
                    groups.Add(key, rows);
                }

                rows.Add(clause);
            }

            if (input == 0 && first.Items.Count > 3 && firstClause.Patterns.Count == 3
                && groups.Values.Sum(rows => rows.Count) == clauses.Length
                && clauses.All(row => row.Patterns[0] is Pattern.Tuple)
                && TryEmitProductChains(groups, first.Items.Count, noMatch))
            {
                residual = [];

                return true;
            }

            if (input == 0 && first.Items.Count == 3 && firstClause.Patterns.Count == 3
                && groups.Values.Sum(rows => rows.Count) == clauses.Length
                && clauses.All(row => row.Patterns[0] is Pattern.Tuple)
                && TryEmitProjectedProducts(groups, noMatch))
            {
                residual = [];

                return true;
            }

            int incoming = clauses[0].Patterns.Count;
            int selector = incoming;
            int payload = incoming + 1;
            var buckets = new List<TerminalTupleBucket>();
            var admitted = new HashSet<Clause>(ReferenceEqualityComparer.Instance);
            var publishedFields = new SortedSet<int>();
            foreach (var (key, rows) in groups)
            {
                if (rows is [var row] && ReadFlatTerminalBucket(row, input) is { } flat)
                {
                    buckets.Add(new(key, flat, null));
                    publishedFields.UnionWith(flat.PublishedFields);
                    admitted.Add(row);
                }
                else if (key is Atom && first.Items.Count == 2
                    && ReadNestedTerminalBucket(rows, input, payload) is { } nested)
                {
                    buckets.Add(new(key, null, nested));
                    publishedFields.Add(1);
                    admitted.UnionWith(rows);
                }
            }

            bool constantGroup = admitted.Count == clauses.Length && buckets.All(bucket =>
                bucket.Flat is { Body.Calls.Length: 0, Body.Result.Value: null });
            if (!constantGroup
                && !buckets.Any(bucket => bucket.Flat?.RequiresFrame == true || bucket.Nested?.Frames.Origins.Count > 0))
            {
                return false;
            }

            // Preserve the complete selector when a partial flat plan would
            // split distinct tags that share their checked field reads.
            if (admitted.Count != clauses.Length && buckets.All(bucket => bucket.Flat is not null)
                && CanUseCompleteFlatTaggedGroup(clauses, input))
            {
                return false;
            }

            var ordered = buckets.OrderBy(bucket => bucket.Key, Comparer<Term>.Create(
                (left, right) => TermOrder.Compare(left, right, exact: true)
            )).ToArray();
            int fallthrough = ordered.Length + 1;
            var blocks = new List<BeamFrameBlock>
            {
                new(
                    0,
                    [fallthrough, .. Enumerable.Range(1, ordered.Length)],
                    [],
                    RequiresFrame: false
                )
            };
            for (int index = 0; index < ordered.Length; index++)
            {
                blocks.Add(new(
                    index + 1,
                    [],
                    [],
                    ordered[index].Flat?.RequiresFrame == true
                ));
            }

            blocks.Add(new(
                fallthrough,
                [],
                [],
                RequiresFrame: false
            ));
            if (BeamFramePlacement.Place(0, blocks) is not { } frames || frames.Owners[0] is not null)
            {
                return false;
            }

            residual = clauses.Where(clause => !admitted.Contains(clause)).ToArray();
            int miss = residual.Length == 0 ? noMatch : Label();
            owner.EmitTuplePart(input, 0, selector);
            foreach (int field in publishedFields)
            {
                owner.EmitTuplePart(input, field, incoming + field);
            }

            if (ordered is [var bucketOnly])
            {
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, selector);
                owner.LiteralOperand(bucketOnly.Key);
                EmitBucket(bucketOnly, frames.Owners[1] is not null);
            }
            else
            {
                int[] labels = ordered.Select(_ => Label()).Reverse().ToArray();
                owner.EmitMembershipSelect(selector, miss, ordered.Select((bucket, index) => (bucket.Key, labels[index])));
                for (int index = ordered.Length - 1; index >= 0; index--)
                {
                    Mark(labels[index]);
                    EmitBucket(ordered[index], frames.Owners[index + 1] is not null);
                }
            }

            if (residual.Length != 0)
            {
                Mark(miss);
            }

            return true;

            void EmitBucket(TerminalTupleBucket selected, bool frame)
            {
                if (selected.Flat is { } flat)
                {
                    EmitTerminalCaseArm(flat.Body, frame);

                    return;
                }

                NestedTerminalBucket bucket = selected.Nested!;
                const int exact = 2;
                const int constructor = 3;
                const int fallback = 4;
                int wrongShape = Label();
                int wrongValue = Label();
                owner.Op(IsTaggedTuple, LabelTag, wrongShape);
                owner.Operand(XRegisterTag, payload);
                owner.Operand(BeamWire.UnsignedTag, bucket.Arity);
                owner.LiteralOperand(bucket.NestedTag);
                foreach (var (index, register) in bucket.Fields)
                {
                    owner.EmitTuplePart(payload, index, register);
                }

                owner.Op(ExactEqualTest, LabelTag, wrongValue);
                owner.Operand(XRegisterTag, bucket.SentinelRegister);
                owner.LiteralOperand(bucket.Sentinel);
                EmitTerminalCaseArm(bucket.Exact, bucket.Frames.Owners[exact] is not null);
                Mark(wrongValue);
                EmitTerminalCaseArm(bucket.Constructor, bucket.Frames.Owners[constructor] is not null);
                Mark(wrongShape);
                EmitTerminalCaseArm(bucket.Fallback, bucket.Frames.Owners[fallback] is not null);
            }
        }

        private FlatTerminalBucket? ReadFlatTerminalBucket(Clause row, int input)
        {
            if (row.Guard is not null || row.Patterns[input] is not Pattern.Tuple tuple
                || !tuple.Items.Skip(1).All(field => field is Pattern.Variable))
            {
                return null;
            }

            int incoming = row.Patterns.Count;
            string[]? parameters = TerminalBucketArguments(row, input, incoming + tuple.Items.Count - 1);
            if (parameters is null)
            {
                return null;
            }

            for (int index = 1; index < tuple.Items.Count; index++)
            {
                parameters[incoming + index] = ((Pattern.Variable)tuple.Items[index]).Name;
            }

            if (!HasDistinctTerminalBindings(parameters)
                || LowerTerminalCaseArm(null, row.Body, parameters) is not { } arm
                || AllocateTerminalCaseRegisters(arm, parameters) is not { } body)
            {
                return null;
            }

            int[] published = arm.Operations.SelectMany(operation => operation.Uses)
                .Where(value => value > incoming && value < parameters.Length)
                .Select(value => value - incoming).Distinct().Order().ToArray();

            return new(
                body,
                arm.RequiresFrame,
                published
            );
        }

        private NestedTerminalBucket? ReadNestedTerminalBucket(
            List<Clause> rows,
            int input,
            int payload
        )
        {
            if (rows is not [{ Guard: null } exact, { Guard: null } constructor, { Guard: null } fallback]
                || exact.Patterns[input] is not Pattern.Tuple
                {
                    Items: [_, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom exactTag }, ..] } exactTuple]
                }
                || constructor.Patterns[input] is not Pattern.Tuple
                {
                    Items: [_, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom constructorTag }, ..] } constructorTuple]
                }
                || fallback.Patterns[input] is not Pattern.Tuple { Items: [_, Pattern.Variable other] }
                || exactTuple.Items.Count != constructorTuple.Items.Count || !exactTag.Equals(constructorTag))
            {
                return null;
            }

            string[]? exactInputs = TerminalBucketArguments(exact, input, payload);
            string[]? constructorInputs = TerminalBucketArguments(constructor, input, payload);
            string[]? fallbackInputs = TerminalBucketArguments(fallback, input, payload);
            if (exactInputs is null || constructorInputs is null || fallbackInputs is null)
            {
                return null;
            }

            fallbackInputs[payload] = other.Name;
            var exactNames = exactInputs.ToList();
            var constructorNames = constructorInputs.ToList();
            var exactUses = LocalFunctionEntries.Walk(exact.Body).OfType<Expr.Variable>()
                .Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            var constructorUses = LocalFunctionEntries.Walk(constructor.Body).OfType<Expr.Variable>()
                .Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            var sourceExactNames = exactNames.ToList();
            var sourceConstructorNames = constructorNames.ToList();
            var fields = new List<(int Index, int Register)>();
            var occupied = new HashSet<int> { payload };
            for (int index = 0; index < exactNames.Count; index++)
            {
                if (exactUses.Contains(exactNames[index]) || constructorUses.Contains(constructorNames[index]))
                {
                    occupied.Add(index);
                }
            }

            Term? sentinel = null;
            int sentinelRegister = -1;
            for (int index = 1; index < exactTuple.Items.Count; index++)
            {
                Pattern fixedField = exactTuple.Items[index];
                if (constructorTuple.Items[index] is not Pattern.Variable variable)
                {
                    return null;
                }

                int register = 0;
                while (occupied.Contains(register))
                {
                    register++;
                }

                if (register >= FirstReservedXRegister)
                {
                    return null;
                }

                if (fixedField is Pattern.Literal literal && sentinel is null)
                {
                    sentinel = literal.Value;
                    sentinelRegister = register;
                }
                else if (fixedField is not Erlang.Pattern.Variable)
                {
                    return null;
                }

                if (fixedField is Pattern.Variable binding)
                {
                    sourceExactNames.Add(binding.Name);
                    Store(exactNames, register, binding.Name);
                }

                sourceConstructorNames.Add(variable.Name);
                Store(constructorNames, register, variable.Name);
                occupied.Add(register);
                fields.Add((index, register));
            }

            if (sentinel is null || !HasDistinctTerminalBindings(sourceExactNames)
                || !HasDistinctTerminalBindings(sourceConstructorNames) || !HasDistinctTerminalBindings(fallbackInputs)
                || LowerTerminalCaseArm(null, exact.Body, exactNames.ToArray()) is not { } matches
                || LowerTerminalCaseArm(null, constructor.Body, constructorNames.ToArray()) is not { } otherwise
                || LowerTerminalCaseArm(null, fallback.Body, fallbackInputs) is not { } onMiss)
            {
                return null;
            }

            var frames = BeamFramePlacement.Place(
                0,
                [
                    new(
                        0,
                        [4, 1],
                        [],
                        RequiresFrame: false
                    ),
                    new(
                        1,
                        [3, 2],
                        [],
                        RequiresFrame: false
                    ),
                    new(
                        2,
                        [],
                        [],
                        matches.RequiresFrame
                    ),
                    new(
                        3,
                        [],
                        [],
                        otherwise.RequiresFrame
                    ),
                    new(
                        4,
                        [],
                        [],
                        onMiss.RequiresFrame
                    )
                ]
            );
            if (frames is null || frames.Owners[0] is not null || frames.Owners[1] is not null
                || AllocateTerminalCaseRegisters(matches, exactNames.ToArray()) is not { } plannedExact
                || AllocateTerminalCaseRegisters(otherwise, constructorNames.ToArray()) is not { } plannedConstructor
                || AllocateTerminalCaseRegisters(onMiss, fallbackInputs) is not { } plannedFallback)
            {
                return null;
            }

            return new(
                exactTag,
                exactTuple.Items.Count,
                sentinel,
                sentinelRegister,
                fields.ToArray(),
                plannedExact,
                plannedConstructor,
                plannedFallback,
                frames
            );

            static void Store(List<string> bindings, int register, string name)
            {
                while (bindings.Count <= register)
                {
                    bindings.Add(VariableScopeNames.Wildcard);
                }

                bindings[register] = name;
            }
        }

        private static string[]? TerminalBucketArguments(Clause clause, int input, int last)
        {
            string[] names = Enumerable.Repeat(VariableScopeNames.Wildcard, last + 1).ToArray();
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (index == input)
                {
                    continue;
                }

                if (clause.Patterns[index] is not Pattern.Variable variable)
                {
                    return null;
                }

                names[index] = variable.Name;
            }

            return names;
        }
    }
}
