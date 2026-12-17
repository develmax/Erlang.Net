using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Expand record fields in their declared order, including each
        // construction site's copied defaults, before finding call lifetimes.
        private static Expr ExpandStackRecords(Expr item) => item switch
        {
            Expr.RecordConstruction { Wildcard: null } record => ExpandStackRecords(RecordExpressions.Create(record)),
            Expr.Tuple tuple => tuple with { Items = tuple.Items.Select(ExpandStackRecords).ToArray() },
            Expr.List list => list with
            {
                Items = list.Items.Select(ExpandStackRecords).ToArray(),
                Tail = list.Tail is null ? null : ExpandStackRecords(list.Tail)
            },
            _ => item
        };

        // Schedule action inputs independently of the cursor pop. A single
        // use can be consumed by the first call or left on the frame for
        // a projection, a final call or a constructor. No instruction is
        // committed until the complete action and all its uses are known.
        private Action<int>? PlanStackPipeline(StackReduction plan, bool states, bool values)
        {
            if (plan.Result is not { } result || plan.Values.Length == 0
                || plan.Target.Arguments.Count != ReductionArgumentCount)
            {
                return null;
            }

            // A projection may have additional total arguments. A checked
            // second projection has two successors, so the first result
            // needs a slot until the failing branch no longer needs its input.
            Expr.Call? extended = null;
            CheckedStackStep? guarded = null;
            if (plan.Key is null && plan.Values.Length > 1
                && result is Expr.Tuple
                {
                    Items: [Expr.Literal tag,
                    Expr.Call { Arguments: [Expr.Variable, _, ..] } producer, var second]
                } record
                && producer.Arguments.Count < ReductionArgumentCount
                && producer.Arguments.Skip(1).All(item => item is Expr.Literal))
            {
                if (second is Expr.If predicate && ReadCheckedStackStep(predicate) is { } checkedCall)
                {
                    guarded = checkedCall;
                    second = checkedCall.Call;
                    result = record with { Items = [tag, producer, second] };
                }

                if (second is Expr.Call { Arguments: [Expr.Variable] })
                {
                    extended = producer;
                }
            }

            var names = plan.Values.Select(v => v.Name).ToArray();
            var used = new HashSet<string>(StringComparer.Ordinal);
            var projections = new List<(Expr.Call Call, string Input)>();
            Expr.Call? collect = null;
            Expr.Variable? collected = null;
            Expr.Call? element = null;
            int elementIndex = 0;
            string? elementSource = null;
            bool valid = true;
            var decision = result as Expr.Case;
            Expr body = Read(decision?.Value ?? result);
            if (!valid || used.Except(names).Any() || projections.Count == 0 && collect is null
                || guarded is not null && (projections.Count != 2 || element is not null || collect is not null))
            {
                return null;
            }

            // The first call can consume X registers directly. Subsequent
            // unary calls exchange their saved operand with the result in
            // X0. Each displaced value occupies the just-expired Y slot.
            Expr.Call first = projections.Count > 0 ? projections[0].Call : collect!;
            var immediate = first.Arguments.OfType<Expr.Variable>().Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            int last = names.Length - 1;
            var slots = names.Reverse().Where(name => used.Contains(name) && !immediate.Contains(name))
                .Select((name, index) => (name, slot: index + 1))
                .ToDictionary(pair => pair.name, pair => pair.slot, StringComparer.Ordinal);
            var saved = new Dictionary<string, int>(slots, StringComparer.Ordinal);
            int held = saved.Count;
            var temporaries = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < projections.Count; i++)
            {
                string name = projections[i].Input;
                if (i > 0)
                {
                    saved[projections[i - 1].Input] = saved[name];
                    saved.Remove(name);
                }

                if (i + 1 == projections.Count)
                {
                    temporaries.Add(name, 0);
                }
            }

            if (elementSource is not null)
            {
                if (!saved.Remove(elementSource, out elementIndex))
                {
                    return null;
                }

                temporaries.Add(elementSource, 1);
            }

            // For a final application all saved values must be consumed
            // before entering the call. Otherwise trimming would also
            // discard a live constructor operand.
            bool nested = projections.Count != 0 && collect is not null;
            if (nested)
            {
                if (element is not null || !saved.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(
                    collect!.Arguments.OfType<Expr.Variable>().Select(v => v.Name).Where(name => !temporaries.ContainsKey(name))))
                {
                    return null;
                }

                temporaries.Clear();
                if (collected is not null)
                {
                    temporaries.Add(collected.Name, 0);
                }
            }

            CallArgumentConstructions? build = null;
            Action? choose = null;
            if (decision is not null)
            {
                if (decision.Value is not Expr.Tuple { Items: [Expr.Call, Expr.Call] }
                    || projections.Count != 1 || element is null || collect is not null
                    || PlanStackPairBranches(plan, decision) is not { } select)
                {
                    return null;
                }

                choose = select;
            }
            else if (body is not Expr.Variable && !ReferenceEquals(body, collect))
            {
                var sources = nested ? new Dictionary<string, int>() : saved;
                build = ReadCallArgumentConstructions(
                    [body],
                    -1,
                    sources,
                    inputs: temporaries
                );
                if (build is not { Moves.Count: 0, Loads.Count: 0, Constants.Count: 0 }
                    || build.Constructions[^1].Register != 0)
                {
                    return null;
                }
            }

            return failure =>
            {
                int live = ReductionArgumentCount;
                int cursor = 3;
                var registers = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < last; i++)
                {
                    if (i != 0 || !values)
                    {
                        owner.EmitNonemptyList(cursor, failure);
                    }

                    bool read = used.Contains(names[i]);
                    int next = i == 0 ? read ? live++ : 2 : cursor;
                    if (read)
                    {
                        int source = i == 0 ? 2 : live++;
                        registers.Add(names[i], source);
                        owner.EmitListParts(
                            cursor,
                            XRegisterTag,
                            source,
                            XRegisterTag,
                            next
                        );
                    }
                    else
                    {
                        owner.Op(GetTail, XRegisterTag, cursor);
                        owner.Operand(XRegisterTag, next);
                    }

                    cursor = next;
                }

                if (last != 0 || !values)
                {
                    owner.EmitNonemptyList(cursor, failure);
                }

                int baseSlot = held + 1;
                int frame = baseSlot + (plan.Key is null ? 5 : 4);
                int state = last > 0 ? baseSlot : baseSlot + 3;
                int reserve = guarded is null ? 0 : 1;
                int reject = guarded is null ? 0 : Label();
                EmitFrameAllocation(live, frame + reserve);
                EmitFrameInitialization(0, reserve);
                for (int i = last - 1; i >= 0; i--)
                {
                    if (slots.TryGetValue(names[i], out int slot))
                    {
                        SaveOutgoingX(registers[names[i]], slot + reserve);
                    }
                }

                var outer = last > 0 ? new[] { 0, 6, 5, 4, 1 } : new[] { 6, 5, 4, 2, 1 };
                for (int i = 0; i < frame - baseSlot; i++)
                {
                    SaveOutgoingX(outer[i], baseSlot + i + reserve);
                }

                if (slots.TryGetValue(names[last], out int keep))
                {
                    owner.EmitListParts(
                        cursor,
                        YRegisterTag,
                        keep + reserve,
                        YRegisterTag,
                        reserve
                    );
                }
                else if (immediate.Contains(names[last]))
                {
                    owner.EmitListParts(
                        cursor,
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        reserve
                    );
                    registers.Add(names[last], 0);
                }
                else
                {
                    owner.Op(GetTail, XRegisterTag, cursor);
                    owner.Operand(YRegisterTag, reserve);
                }

                Prepare(first, registers, null);
                var at = EmitBranchCall(first, location);
                for (int i = 1; i < projections.Count; i++)
                {
                    var (call, source) = projections[i];
                    if (guarded is null)
                    {
                        owner.Op(Swap, YRegisterTag, slots[source]);
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        int input = slots[source] + reserve;
                        SaveOutgoingX(0, 0);
                        owner.EmitRecordTest(
                            reject,
                            YRegisterTag,
                            input,
                            guarded.Tag,
                            guarded.Width
                        );
                        ReloadOutgoingY(input, 0);
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            input
                        );
                        EmitRangeTrim(reserve, frame);
                    }

                    at = EmitBranchCall(call, at);
                }

                if (nested)
                {
                    var current = new Dictionary<string, int>(StringComparer.Ordinal) { [projections[^1].Input] = 0 };
                    Prepare(collect!, current, saved);
                    if (held > 0)
                    {
                        // beam_trim accounts for the live stack suffix
                        // moved from Y0 as well as the trim instruction.
                        if (held < 3 && collect!.Module is { } module && BeamTrimBifs.IsPure(module, collect.Function, collect.Arguments.Count))
                        {
                            owner.EmitSlotKills(Enumerable.Range(1, held).ToArray());
                        }
                        else
                        {
                            owner.MoveRegister(
                                YRegisterTag,
                                0,
                                YRegisterTag,
                                held
                            );
                            frame -= held;
                            state -= held;
                            baseSlot -= held;
                            EmitRangeTrim(held, frame);
                        }
                    }

                    at = EmitBranchCall(collect!, at);
                }

                if (element is not null)
                {
                    EmitStackElement(
                        element,
                        YRegisterTag,
                        elementIndex,
                        1,
                        at
                    );
                }

                int words = ConsHeapWords + (build?.Constructions.Sum(op => op.HeapWords) ?? 0);
                choose?.Invoke();
                EmitOwnedRecordHeap(words, element is null || choose is not null ? 1 : 2);
                if (build is not null)
                {
                    EmitCallArgumentConstructions(build, -1, heapChecked: true);
                }

                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitStackHead(
                    (Expr.Call)plan.Target.Arguments[0],
                    state,
                    last == 0 && states,
                    true,
                    YRegisterTag
                );
                for (int i = 0; i < frame - baseSlot; i++)
                {
                    ReloadOutgoingY(baseSlot + i, outer[i] == 0 ? 2 : outer[i]);
                }

                if (plan.Key is not null)
                {
                    owner.EmitConstant(plan.Key, 1);
                }

                EmitProtectedProjectionTail(plan.Target, frame, location);
                if (guarded is not null)
                {
                    Mark(reject);
                    EmitOwnedRecordHeap(3, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(guarded.Reason);
                    owner.Operand(YRegisterTag, slots[projections[1].Input] + reserve);
                    owner.EmitConstant(guarded.Position, 0);
                    EmitProtectedProjectionTail(guarded.Exit, frame + reserve, location);
                }
            };

            void Prepare(Expr.Call call, Dictionary<string, int> args, Dictionary<string, int>? inputs)
            {
                List<(int Destination, int Source)> moves = [];
                List<(int Destination, int Source)> loads = [];
                List<(int Destination, Term Value)> constants = [];
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    if (call.Arguments[i] is Expr.Variable variable)
                    {
                        if (args.TryGetValue(variable.Name, out int source))
                        {
                            if (source != i)
                            {
                                moves.Add((i, source));
                            }
                        }
                        else
                        {
                            loads.Add((i, inputs![variable.Name]));
                        }
                    }
                    else
                    {
                        constants.Add((i, ((Expr.Literal)call.Arguments[i]).Value));
                    }
                }

                owner.EmitOrderedTailMoves(moves, constants, loads);
            }

            Expr Read(Expr item)
            {
                if (!valid)
                {
                    return item;
                }

                if (item is Expr.Variable variable)
                {
                    valid = used.Add(variable.Name);

                    return item;
                }

                if (TryFoldSourceConstant(item, out var literal))
                {
                    return new Expr.Literal(literal);
                }

                if (item is Expr.Tuple tuple)
                {
                    return tuple with
                    {
                        Items = tuple.Items.Select(Read).ToArray()
                    };
                }

                if (item is Expr.List list)
                {
                    var items = list.Items.Select(Read).ToArray();

                    return list with
                    {
                        Items = items,
                        Tail = list.Tail is null ? null : Read(list.Tail)
                    };
                }

                if (item is not Expr.Call call || collect is not null || element is not null || call.DynamicRemote)
                {
                    valid = false;

                    return item;
                }

                if (call.Function == AutoImportNames.Element && owner.ResolvesErlangBif(call)
                    && call.Arguments is [Expr.Literal { Value: Integer }, Expr.Variable tupleSource])
                {
                    element = call;
                    elementSource = tupleSource.Name;

                    return Read(tupleSource);
                }

                bool make = call.Module == ErlangModuleNames.Module
                    && call.Function == FunctionReferenceLoweringNames.MakeFunction && call.Arguments.Count == 3;
                if (!make && (!BindActionCall(ref call) || call.Module is null && !HasOrdinaryClosedTryTarget(call)))
                {
                    valid = false;

                    return item;
                }

                if (ReferenceEquals(extended, item) && call.Arguments[0] is Expr.Variable projected)
                {
                    projections.Add((call, projected.Name));

                    return Read(projected);
                }

                if (call.Arguments is [Expr.Variable single])
                {
                    projections.Add((call, single.Name));

                    return Read(single);
                }

                // A collector either consumes simple arguments directly
                // or follows independent unary projections. Mixing another
                // subtree with the collector would need a distinct interval.
                if (projections.Count != 0 || call.Arguments.Count >= ReductionArgumentCount
                    || call.Arguments.Any(arg => arg is not (Expr.Variable or Expr.Call)
                        && !TryFoldSourceConstant(arg, out _)
                        || arg is Expr.Call { Arguments: not [Expr.Variable] }))
                {
                    valid = false;

                    return item;
                }

                var args = call.Arguments.Select(Read).ToArray();
                if (!valid || collect is not null || element is not null
                    || args.Any(arg => arg is not (Expr.Variable or Expr.Literal)))
                {
                    valid = false;

                    return item;
                }

                collect = call with
                {
                    Arguments = args
                };
                if (ReferenceEquals(item, result))
                {
                    return collect;
                }

                if (projections.Count == 0)
                {
                    valid = false;

                    return item;
                }

                collected = new Expr.Variable(projections[0].Input);

                return collected;
            }
        }

        // A pair produced by an ordinary call and a checked tuple projection
        // need not be materialized when it is consumed only by a case.
        // Branches test the first column, then the second column's spine.
        private Action? PlanStackPairBranches(StackReduction plan, Expr.Case choice)
        {
            if (choice.Clauses.Count < 3 || choice.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable argument]
                    }]
                } fallback || !DistinctBindings(tag, argument)
                || parentFunction is not { } function
                || function.Clauses.FirstOrDefault(row => row.Body is Expr.Sequence
                {
                    Items: [.., Expr.Match { Value: Expr.Sequence { Items: [var read, _] } }, _]
                } && ReferenceEquals(read, plan.Read)) is not { } arm
                || arm.Body is not Expr.Sequence { Items: [.., Expr.Match { Pattern: Erlang.Pattern.Variable output }, _] })
            {
                return null;
            }

            var scope = arm.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            scope.UnionWith(Semantics.Variables(plan.Read.Pattern));
            scope.Add(output.Name);
            if (plan.Pop is not null)
            {
                scope.UnionWith(Semantics.Variables(plan.Pop.Pattern));
            }

            if (scope.Contains(tag.Name) || scope.Contains(argument.Name)
                || Build(fallback.Body, new(StringComparer.Ordinal) { [tag.Name] = 0, [argument.Name] = 1 }) is not { } other)
            {
                return null;
            }

            var rows = new SortedDictionary<Atom, (Action? Empty, Action? Single, Atom? Tag, int Width)>(AtomDispatchOrder);
            foreach (var clause in choice.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom atom }, Erlang.Pattern.List { Tail: null } list]
                        }]
                    })
                {
                    return null;
                }

                rows.TryGetValue(atom, out var row);
                if (list.Items.Count == 0)
                {
                    if (row.Empty is not null || !TryFoldSourceConstant(ExpandStackRecords(clause.Body), out var literal))
                    {
                        return null;
                    }

                    row.Empty = () => owner.EmitConstant(literal, 0);
                }
                else if (row.Single is null && list.Items is [var item])
                {
                    Erlang.Pattern.Variable name;
                    if (item is Erlang.Pattern.Variable head)
                    {
                        name = head;
                    }
                    else if (item is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var shape)
                        && shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom record }, ..] } tuple
                        && tuple.Items.Skip(1).All(IsWildcard))
                    {
                        name = binding;
                        row.Tag = record;
                        row.Width = tuple.Items.Count;
                    }
                    else
                    {
                        return null;
                    }

                    if (IsWildcard(name) || scope.Contains(name.Name))
                    {
                        return null;
                    }

                    row.Single = clause.Body is Expr.Variable selected && selected.Name == name.Name
                        ? () => owner.MoveToX0(XRegisterTag, 2)
                        : Build(clause.Body, new(StringComparer.Ordinal)
                        {
                            [name.Name] = 2
                        });
                    if (row.Single is null)
                    {
                        return null;
                    }
                }
                else
                {
                    return null;
                }

                rows[atom] = row;
            }

            if (rows.Count < 2)
            {
                return null;
            }

            return () =>
            {
                var labels = rows.Reverse().ToDictionary(pair => pair.Key,
                    pair => (Entry: Label(), Empty: pair.Value.Single is not null && pair.Value.Empty is not null ? Label() : 0));
                int rest = Label();
                int join = Label();
                owner.EmitMembershipSelect(0, rest, rows.Keys.Select(key => ((Term)key, labels[key].Entry)));
                foreach (var (key, row) in rows.Reverse())
                {
                    var (entry, nil) = labels[key];
                    Mark(entry);
                    if (row.Single is not null)
                    {
                        owner.EmitNonemptyList(1, nil == 0 ? rest : nil);
                        owner.EmitListParts(
                            1,
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            3
                        );
                        if (row.Tag is not null)
                        {
                            EmitDetailRecordTest(
                                2,
                                row.Width,
                                row.Tag,
                                rest
                            );
                        }

                        owner.EmitNilTest(XRegisterTag, 3, rest);
                        row.Single();
                        JumpTo(join);
                    }

                    if (row.Empty is not null)
                    {
                        if (nil != 0)
                        {
                            Mark(nil);
                        }

                        owner.EmitNilTest(XRegisterTag, 1, rest);
                        row.Empty();
                        JumpTo(join);
                    }
                }

                Mark(rest);
                other();
                Mark(join);
            };

            Action? Build(Expr result, Dictionary<string, int> inputs)
            {
                var expanded = ExpandStackRecords(result);
                if (expanded is not (Expr.Tuple or Expr.List)
                    || ReadCallArgumentConstructions(
                        [expanded],
                        -1,
                        new Dictionary<string, int>(),
                        inputs: inputs
                    ) is not { Moves.Count: 0, Loads.Count: 0, Constants.Count: 0 } build)
                {
                    return null;
                }

                return () => EmitCallArgumentConstructions(build, -1);
            }
        }

        private void EmitStackElement(
            Expr.Call call,
            int tag,
            int source,
            int destination,
            BeamSourceLocation previous
        )
        {
            owner.EmitCallLine(call, previous);
            EmitElementInstruction(0);
            owner.LiteralOperand(((Expr.Literal)call.Arguments[0]).Value);
            owner.Operand(tag, source);
            owner.Operand(XRegisterTag, destination);
        }
    }
}
