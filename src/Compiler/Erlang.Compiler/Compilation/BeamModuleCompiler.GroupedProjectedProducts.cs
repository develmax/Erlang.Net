using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedControl(
            Expr.Match Match,
            Expr.Call Project,
            Expr.Call Create,
            string Handle,
            string Field,
            int Width,
            Expr.Call Consume,
            Term Parameter
        );

        private sealed record ProjectedGroup(
            string Name,
            SavedConstructorEffect Open,
            List<ProjectedControl> Rows,
            Expr.Call Consume,
            Term Parameter
        );

        private bool TryEmitGroupedProjectedProducts(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable parent, Erlang.Pattern.Variable context, Erlang.Pattern.Variable config] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable shared, Value: Expr.Call { Arguments.Count: 0 } seed },
                            Expr.Match { Pattern: Erlang.Pattern.Tuple columns, Value: Expr.Call { Arguments.Count: 0 } source },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable panel,
                            Value: Expr.Call { Arguments: [Expr.Variable argument] } create
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable layout, Value: Expr.Call container },
                            ..,
                            Expr.Call { Arguments: [Expr.Variable head, Expr.Variable root] } attach,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable token,
                            Value: Expr.Call { Arguments: [Expr.Variable options, var timeout] } start
                        },
                            Expr.Tuple { Items: [Expr.Variable retained, var record] }
                        ]
                    } sequence
                }
            ] || !DistinctBindings(
                parent,
                context,
                config,
                shared,
                panel,
                layout,
                token
            ) || columns.Items.Count < 2
                || !IndependentVariables(
                    columns.Items,
                    parent,
                    context,
                    config,
                    shared,
                    panel,
                    layout,
                    token
                )
                || columns.Items.Any(IsWildcard)
                || parent.Name != argument.Name || head.Name != panel.Name || root.Name != layout.Name
                || options.Name != config.Name || retained.Name != panel.Name
                || !TryFoldSourceConstant(timeout, out var setting) || !HasFixedTupleCallResult(source, columns.Items.Count)
                || !TryResolveOrdinaryCallTarget(seed, out var origin) || !TryResolveOrdinaryCallTarget(source, out var supply)
                || !TryResolveOrdinaryCallTarget(create, out var make) || !TryResolveOrdinaryCallTarget(attach, out var link)
                || !TryResolveOrdinaryCallTarget(start, out var startModule)
                || ReadSavedConstructorEffect(container, []) is not { } open
                || ReadProjectionFields(record) is not { Count: > 0 } fields)
            {
                return false;
            }

            var names = new HashSet<string>([parent.Name, context.Name, config.Name, shared.Name, panel.Name, layout.Name, token.Name]);
            names.UnionWith(columns.Items.Cast<Erlang.Pattern.Variable>().Select(v => v.Name));
            int cursor = 4;
            int stop = sequence.Items.Count - 3;
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            var groups = new List<ProjectedGroup>();
            var labels = new List<string>();
            while (cursor < stop && sequence.Items[cursor] is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable group, Value: Expr.Call init
                })
            {
                if (IsWildcard(group) || !names.Add(group.Name) || ReadSavedConstructorEffect(init, []) is not { } setup)
                {
                    return false;
                }
                cursor++;
                int begin = cursor;
                while (cursor < stop && sequence.Items[cursor] is Expr.Match { Pattern: Erlang.Pattern.Tuple })
                {
                    cursor++;
                }
                int count = cursor - begin;
                if (count == 0 || cursor + count > stop || labels.Count + count > columns.Items.Count)
                {
                    return false;
                }

                var rows = new List<ProjectedControl>();
                for (int i = 0; i < count; i++)
                {
                    if (sequence.Items[begin + i] is not Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable child, .., Erlang.Pattern.Variable stored] } product,
                            Value: Expr.Call { Arguments: [Expr.Variable host, Expr.Call project] } display
                        } match || !IndependentVariables(product.Items) || IsWildcard(child) || IsWildcard(stored)
                        || host.Name != panel.Name || !MatchesVariables(project.Arguments, (Erlang.Pattern.Variable)columns.Items[labels.Count], shared)
                        || sequence.Items[cursor++] is not Expr.Call { Arguments: [Expr.Variable receiver, Expr.Variable consumed, var detail] } add
                        || receiver.Name != group.Name || consumed.Name != child.Name || !TryFoldSourceConstant(detail, out var parameter)
                        || !TryResolveOrdinaryCallTarget(project, out var mapper)
                        || !TryResolveOrdinaryCallTarget(display, out var producer)
                        || !TryResolveOrdinaryCallTarget(add, out var connect)
                        || product.Items.Cast<Erlang.Pattern.Variable>().Any(v => !IsWildcard(v) && !names.Add(v.Name)))
                    {
                        return false;
                    }
                    rows.Add(new(
                        match,
                        project with { Module = mapper },
                        display with { Module = producer },
                        child.Name,
                        stored.Name,
                        product.Items.Count,
                        add with { Module = connect },
                        parameter
                    ));
                    labels.Add(stored.Name);
                }
                groups.Add(new(
                    group.Name,
                    setup,
                    rows,
                    attach,
                    Nil.Value
                ));
            }

            if (groups.Count < 2 || groups[^1].Rows.Count != 1 || labels.Count != columns.Items.Count)
            {
                return false;
            }

            while (cursor < stop && sequence.Items[cursor] is Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var rhs })
            {
                if (IsWildcard(binding) || !names.Add(binding.Name)
                    || !TryFoldSourceConstant(SubstituteConstants(rhs, constants), out var value))
                {
                    return false;
                }
                constants.Add(binding.Name, value);
                cursor++;
            }
            if (stop - cursor != groups.Count)
            {
                return false;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                if (sequence.Items[cursor++] is not Expr.Call { Arguments: [Expr.Variable basis, Expr.Variable row, var spec] } add
                    || basis.Name != layout.Name || row.Name != groups[i].Name
                    || !TryFoldSourceConstant(SubstituteConstants(spec, constants), out var literal)
                    || !TryResolveOrdinaryCallTarget(add, out var target))
                {
                    return false;
                }
                groups[i] = groups[i] with { Consume = add with { Module = target }, Parameter = literal };
            }

            var result = new List<(string? Name, Term? Literal)>();
            Expr.Binary[]? links = null;
            foreach (var field in fields)
            {
                if (field is Expr.Variable v && (v.Name == parent.Name || v.Name == context.Name
                    || v.Name == panel.Name || v.Name == layout.Name || v.Name == token.Name))
                {
                    result.Add((v.Name, null));
                }
                else if (TryFoldSourceConstant(SubstituteConstants(field, constants), out var literal))
                {
                    result.Add((null, literal));
                }
                else if (links is null && ReadAppendSpine(field) is var spine
                    && spine.Terms.Select(x => (x as Expr.Variable)?.Name).SequenceEqual(labels))
                {
                    links = spine.Links;
                    result.Add((null, null));
                }
                else
                {
                    return false;
                }
            }
            if (links is null)
            {
                return false;
            }

            // A nonterminal group keeps each matched product only until its
            // handle is attached. Its final field lives through the suffix.
            // The terminal singleton can consume the two source slots.
            int live = 7;
            int frame = live;
            foreach (var group in groups.SkipLast(1))
            {
                frame = Math.Max(frame, live + 1 + 2 * group.Rows.Count);
                live += 1 + group.Rows.Count;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal);
            var errors = new List<(int Label, ProjectedControl Control)>();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitFrameAllocation(5, frame);
            EmitFrameInitialization(0, frame - 3);
            SaveOutgoingX(4, slots[config.Name] = frame - 3);
            SaveOutgoingX(3, slots[context.Name] = frame - 2);
            SaveOutgoingX(1, slots[parent.Name] = frame - 1);
            var at = EmitBranchCall(seed with { Module = origin }, location);
            SaveOutgoingX(0, Acquire(shared.Name));
            at = EmitBranchCall(source with { Module = supply }, at);
            string tupleName = ((Erlang.Pattern.Variable)columns.Items[0]).Name;
            SaveOutgoingX(0, Acquire(tupleName));
            ReloadOutgoingY(slots[parent.Name], 0);
            at = EmitBranchCall(create with { Module = make }, at);
            SaveOutgoingX(0, Acquire(panel.Name));
            at = EmitSavedConstructorEffect(open, at);
            SaveOutgoingX(0, Acquire(layout.Name));

            int index = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                bool terminal = i == groups.Count - 1;
                at = EmitSavedConstructorEffect(group.Open, at);
                int selected = terminal ? slots[shared.Name] : Acquire(group.Name);
                for (int j = 0; j < group.Rows.Count; j++)
                {
                    var item = group.Rows[j];
                    if (j == 0)
                    {
                        EmitSavedProjectionPair(
                            selected,
                            slots[tupleName],
                            index,
                            slots[shared.Name],
                            terminal,
                            false
                        );
                    }
                    else
                    {
                        EmitSavedRecordField(slots[tupleName], index, 0);
                        ReloadOutgoingY(slots[shared.Name], 1);
                    }
                    index++;
                    if (terminal)
                    {
                        owner.EmitSlotKills([slots[tupleName]]);
                        slots.Remove(shared.Name);
                        slots.Add(group.Name, selected);
                    }
                    at = EmitBranchCall(item.Project, at);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(slots[panel.Name], 0);
                    at = EmitBranchCall(item.Create, at);
                    if (!terminal)
                    {
                        SaveOutgoingX(0, Acquire(item.Handle));
                    }
                    int failed = Label();
                    errors.Add((failed, item));
                    EmitTupleArityGuard(0, item.Width, failed);
                    if (terminal)
                    {
                        owner.EmitTuplePart(0, 0, 1);
                        int freed = slots[tupleName];
                        slots.Remove(tupleName);
                        slots.Add(item.Field, freed);
                        EmitRangeProjection(0, item.Width - 1, freed);
                    }
                    else
                    {
                        EmitRangeProjection(0, item.Width - 1, Acquire(item.Field));
                    }
                }

                foreach (var item in group.Rows)
                {
                    if (!terminal)
                    {
                        EmitSavedRecordField(slots[item.Handle], 0, 1);
                    }
                    owner.EmitConstant(item.Parameter, 2);
                    if (!terminal)
                    {
                        Release(item.Handle, i == groups.Count - 2);
                    }
                    ReloadOutgoingY(slots[group.Name], 0);
                    at = EmitBranchCall(item.Consume, at);
                }
            }
            foreach (var group in groups)
            {
                ReloadOutgoingY(slots[group.Name], 1);
                owner.EmitConstant(group.Parameter, 2);
                Release(group.Name, true);
                ReloadOutgoingY(slots[layout.Name], 0);
                at = EmitBranchCall(group.Consume, at);
            }

            ReloadOutgoingY(slots[layout.Name], 1);
            ReloadOutgoingY(slots[panel.Name], 0);
            at = EmitBranchCall(attach with { Module = link }, at);
            owner.EmitConstant(setting, 1);
            ReloadOutgoingY(slots[config.Name], 0);
            owner.EmitSlotKills([slots[config.Name]]);
            at = EmitBranchCall(start with { Module = startModule }, at);
            int savedToken = slots[config.Name];
            slots.Remove(config.Name);
            slots.Add(token.Name, savedToken);

            for (int i = links.Length - 1; i >= 0; i--)
            {
                if (i == links.Length - 1)
                {
                    ReloadOutgoingY(slots[labels[i]], 2);
                    SaveOutgoingX(0, savedToken);
                    ReloadOutgoingY(slots[labels[i + 1]], 1);
                    owner.EmitSlotKills(new[] { slots[labels[i]], slots[labels[i + 1]] }.Order().ToArray());
                    slots.Remove(labels[i + 1]);
                    owner.MoveToX0(XRegisterTag, 2);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(slots[labels[i]], 0);
                    if (i > 0)
                    {
                        owner.EmitSlotKills([slots[labels[i]]]);
                    }
                }
                slots.Remove(labels[i]);
                if (i == 0)
                {
                    Trim(slots.Values.Min());
                }
                owner.EmitArithmeticLine(links[i].SourceLine, ref at);
                EmitAppend();
            }

            EmitOwnedRecordHeap(fields.Count + 1 + 3, 1);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var component in result)
            {
                if (component.Name is not null)
                {
                    owner.Operand(YRegisterTag, slots[component.Name]);
                }
                else if (component.Literal is not null)
                {
                    owner.LiteralOperand(component.Literal);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, slots[panel.Name]);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
            foreach (var error in errors.AsEnumerable().Reverse())
            {
                EmitBinaryDetailBadMatch(error.Label, error.Control.Match, error.Control.Create);
            }

            return true;

            int Acquire(string name)
            {
                int slot = frame - 1;
                while (slots.ContainsValue(slot))
                {
                    slot--;
                }
                slots.Add(name, slot);

                return slot;
            }

            void Release(string name, bool compact)
            {
                int slot = slots[name];
                slots.Remove(name);
                if (!compact)
                {
                    owner.EmitSlotKills([slot]);

                    return;
                }
                if (slot != 0 && slots.ContainsValue(0))
                {
                    var low = slots.First(p => p.Value == 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        slot
                    );
                    slots[low.Key] = slot;
                }
                else if (slot > slots.Values.Min())
                {
                    owner.EmitSlotKills([slot]);
                }
                Trim(slots.Values.Min());
            }

            void Trim(int delta)
            {
                if (delta == 0)
                {
                    return;
                }
                frame -= delta;
                EmitRangeTrim(delta, frame);
                foreach (string key in slots.Keys.ToArray())
                {
                    slots[key] -= delta;
                }
            }
        }
    }
}
