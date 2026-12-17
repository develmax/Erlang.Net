using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record EventEnvelope(
            Clause Row,
            Atom Key,
            Atom Tag,
            Atom Owner,
            Atom Selector,
            Erlang.Pattern Argument,
            Erlang.Pattern? Result
        );

        private static EventEnvelope? ReadEventEnvelope(Clause row)
        {
            if (row.Patterns is not [Erlang.Pattern.Literal { Value: Atom key },
                Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom module }, Erlang.Pattern.Literal { Value: Atom selector }, var input]
                    }, ..]
                } tuple, ..]
                || tuple.Items.Count > 3)
            {
                return null;
            }

            return new(
                row,
                key,
                tag,
                module,
                selector,
                input,
                tuple.Items.Count == 3 ? tuple.Items[2] : null
            );
        }

        private void EmitEnvelopeProjection(
            EventEnvelope row,
            int register,
            int destination,
            int failure
        )
        {
            owner.EmitTuplePart(1, 0, register);
            owner.EmitAtomTest(register, row.Tag.Name, failure);
            owner.EmitTuplePart(1, 1, register);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                register,
                row.Owner,
                3
            );
            owner.EmitTuplePart(register, 1, register + 1);
            owner.EmitAtomTest(register + 1, row.Selector.Name, failure);
            owner.EmitTuplePart(register, 2, destination);
        }

        private void EmitPrefixedResultList(Term prefix, bool appendState)
        {
            EmitOwnedRecordHeap(appendState ? 7 : 4, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(prefix);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            if (appendState)
            {
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            }

            owner.EmitFrameReturn(appendState ? 1 : 0);
        }

        private Action<int>? ReadPrefixedReport(EventEnvelope row, int failure)
        {
            if (row.Row is not
                {
                    Guard: null, Body: Expr.List
                    {
                        Items: [var prefix, Expr.Call
                        {
                            Arguments: [
                var text, Expr.List { Items: [Expr.Variable value, Expr.Call inner], Tail: null }]
                        } format], Tail: null
                    }
                }
                || row.Argument is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right], Tail: null }
                || !DistinctBindings(left, right) || value.Name != left.Name || !MatchesVariables(inner.Arguments, right)
                || !BindActionCall(ref inner) || !BindActionCall(ref format)
                || !TryFoldSourceConstant(prefix, out var lead) || !TryFoldSourceConstant(text, out var template))
            {
                return null;
            }

            return _ =>
            {
                EmitEnvelopeProjection(
                    row,
                    2,
                    2,
                    failure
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
                EmitFrameAllocation(5, 1);
                SaveOutgoingX(3, 0);
                owner.MoveToX0(XRegisterTag, 4);
                var at = EmitBranchCall(inner, owner.lastEmittedLine);
                EmitOwnedRecordHeap(4, 1);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    null,
                    0,
                    0
                );
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0,
                    1
                );
                EmitRangeTrim(1, 0);
                owner.EmitConstant(template, 0);
                EmitBranchCall(format, at);
                EmitPrefixedResultList(lead, false);
            };
        }

        private bool TryEmitTaggedEventReports(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2 || function.Clauses.Count < 4)
            {
                return false;
            }

            var events = new SortedDictionary<Atom, List<EventEnvelope>>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var clause in function.Clauses)
            {
                if (ReadEventEnvelope(clause) is not { } row)
                {
                    return false;
                }

                if (!events.TryGetValue(row.Key, out var rows))
                {
                    rows = [];
                    events.Add(row.Key, rows);
                }

                rows.Add(row);
            }

            if (events.Count < 2)
            {
                return false;
            }

            var plans = new Dictionary<Atom, Action<int>>();
            Term? shared = null;
            foreach (var (tag, rows) in events)
            {
                if (rows.Count is not (2 or 3) || rows[0] is not { Result: null } call
                    || rows[^1] is not { Row.Guard: null, Result: Erlang.Pattern.Variable, Argument: Erlang.Pattern.Literal count } returned
                    || !TryFoldSourceConstant(returned.Row.Body, out var skipped) || !(shared ??= skipped).Equals(skipped))
                {
                    return false;
                }

                var run = rows.Count == 2 ? ReadPrefixedReport(call, failure)
                    : rows[1] is { Row.Guard: null, Result: null, Argument: Erlang.Pattern.Variable } fallback
                        && fallback.Tag.Equals(call.Tag) && fallback.Owner.Equals(call.Owner) && fallback.Selector.Equals(call.Selector)
                        && TryFoldSourceConstant(fallback.Row.Body, out var no) && no.Equals(skipped)
                        ? ReadColumnReport(call, failure) : null;
                if (run is null)
                {
                    return false;
                }

                plans.Add(
                    tag,
                    exit =>
                {
                    int triple = Label();
                    int pair = Label();
                    owner.EmitTupleArityDispatch(failure, [(2, pair), (3, triple)], 1);
                    Mark(triple);
                    owner.EmitTuplePart(1, 0, 2);
                    owner.EmitAtomTest(2, returned.Tag.Name, failure);
                    owner.EmitTuplePart(1, 1, 2);
                    EmitColumnComparison(2, new TupleTerm([returned.Owner, returned.Selector, count.Value]), failure);
                    JumpTo(exit);
                    Mark(pair);
                    run(exit);
                }
                );
            }

            // Exit labels are allocated before the per-arm labels and normalized by the final BEAM label pass.
            var labels = events.Keys.Select(_ => Label()).Reverse().ToArray();
            int done = Label();
            owner.EmitMembershipSelect(0, failure, events.Keys.Select((key, i) => ((Term)key, labels[i])));
            for (int i = labels.Length - 1; i >= 0; i--)
            {
                Mark(labels[i]);
                plans[events.Keys.ElementAt(i)](done);
            }

            Mark(done);
            owner.EmitLiteralReturn(shared!);

            return true;
        }

        private Action<int>? ReadColumnReport(EventEnvelope row, int failure)
        {
            if (row.Argument is not Erlang.Pattern.List { Tail: null, Items: [var first, var second] }
                || ReadEventRecord(first) is not { Alias: null } inbound || ReadEventRecord(second) is not { Alias: null } context
                || inbound.Fields.Keys.Intersect(context.Fields.Keys).Any()
                || row.Row.Body is not Expr.List
                {
                    Tail: null, Items: [Expr.Call
                    {
                        Arguments: [
                    var template, Expr.List
                        {
                            Tail: null, Items: [Expr.Call self, Expr.Variable metadata,
                        Expr.Call
                            {
                                Function: AutoImportNames.Element, DynamicRemote: false, Arguments: [
                            Expr.Literal { Value: Integer position }, Expr.Variable input]
                            } element]
                        }]
                    } header,
                    Expr.Case { Value: Expr.Variable examined, Clauses: [_, .., var last] } choice]
                }
                || !IsReceiverSelf(self) || !owner.ResolvesErlangBif(element) || !BindActionCall(ref header)
                || !TryFoldSourceConstant(template, out var format) || !inbound.Fields.TryGetValue(input.Name, out int field)
                || !context.Fields.TryGetValue(metadata.Name, out int info) || input.Name != examined.Name
                || row.Row.Guard is not Expr.Call guard || !IsTypeCheck(guard, AutoImportNames.IsTuple, input.Name)
                || last is not
                {
                    Guard: null, Patterns: [var wildcard], Body: Expr.Call
                    {
                        Arguments: [var prefix,
                    Expr.List { Tail: null, Items: [Expr.Variable original] }]
                    } fallback
                }
                || !IsEffectWildcard(wildcard) || input.Name != original.Name || !BindActionCall(ref fallback)
                || !TryFoldSourceConstant(prefix, out var defaultText))
            {
                return null;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, (Erlang.Pattern.Tuple Pattern, Action<int> Body)>>();
            var initial = inbound.Fields.Keys.Concat(context.Fields.Keys).ToHashSet(StringComparer.Ordinal);
            var rows = choice.Clauses.SkipLast(1).ToArray();
            foreach (var arm in rows)
            {
                if (arm is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom key }, ..]
                        } tuple],
                        Body: Expr.Call { Arguments: [Expr.List { Tail: null } list] } call
                    }
                    || !BindActionCall(ref call) || list.Items.Count == 0 || tuple.Items.Count >= FirstReservedXRegister)
                {
                    return null;
                }

                int width = tuple.Items.Count;
                bool shared = rows.Count(other => other.Patterns[0] is Erlang.Pattern.Tuple pattern && pattern.Items.Count == width) > 1;
                if (!groups.TryGetValue(width, out var tags))
                {
                    tags = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(width, tags);
                }

                if (ReadReportProducts(
                    tuple,
                    list,
                    initial,
                    shared
                ) is not { } emit
                    || !tags.TryAdd(key, (tuple, miss =>
                    {
                        emit(miss);
                        EmitReportConclusion(call, null);
                    }
                )))
                {
                    return null;
                }
            }

            if (groups.Count < 2)
            {
                return null;
            }

            return skip =>
            {
                EmitEnvelopeProjection(
                    row,
                    2,
                    0,
                    failure
                );
                owner.EmitNonemptyList(0, skip);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitRecordTest(
                    skip,
                    XRegisterTag,
                    1,
                    inbound.Tag,
                    inbound.Count
                );
                owner.EmitNonemptyList(0, skip);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                owner.EmitRecordTest(
                    skip,
                    XRegisterTag,
                    2,
                    context.Tag,
                    context.Count
                );
                owner.EmitNilTest(XRegisterTag, 0, skip);
                owner.EmitTuplePart(1, field, 0);
                owner.Op(IsTuple, LabelTag, skip);
                owner.Operand(XRegisterTag, 0);
                EmitReceiverSelf(1);
                owner.EmitCallLine(element, owner.lastEmittedLine);
                EmitElementInstruction(0);
                owner.LiteralOperand(position);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(XRegisterTag, 3);
                EmitFrameAllocation(4, 4, 6);
                EmitFrameInitialization(0, 3);
                SaveOutgoingX(0, 3);
                owner.EmitTuplePart(2, info, 0);
                EmitFormatCons(
                    XRegisterTag,
                    3,
                    null,
                    0,
                    2
                );
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2,
                    0
                );
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    1
                );
                owner.EmitConstant(format, 0);
                EmitBranchCall(header, owner.lastEmittedLine);
                SaveOutgoingX(0, 2);

                int unknown = Label();
                var labels = groups.Keys.Reverse().ToDictionary(width => width, _ => Label());
                owner.EmitKnownTupleArities(
                    unknown,
                    groups.Keys.Select(width => (width, labels[width])).ToArray(),
                    3,
                    YRegisterTag
                );
                foreach (var (width, tags) in groups.Reverse())
                {
                    Mark(labels[width]);
                    owner.EmitTuplePart(
                        3,
                        0,
                        0,
                        YRegisterTag
                    );
                    if (tags.Count == 1)
                    {
                        owner.EmitAtomTest(0, tags.Keys.First().Name, unknown);
                        tags.Values.First().Body(unknown);
                    }
                    else
                    {
                        EmitSavedTuplePart(
                            3,
                            1,
                            YRegisterTag,
                            1
                        );
                        owner.EmitTuplePart(
                            3,
                            2,
                            1,
                            YRegisterTag
                        );
                        EmitSavedTuplePart(
                            3,
                            3,
                            YRegisterTag,
                            0
                        );
                        var alternatives = tags.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
                        owner.EmitMembershipSelect(0, unknown, tags.Keys.Select(tag => ((Term)tag, alternatives[tag])));
                        foreach (var (key, arm) in tags.Reverse())
                        {
                            Mark(alternatives[key]);
                            arm.Body(unknown);
                        }
                    }
                }

                Mark(unknown);
                EmitOwnedRecordHeap(2, 0);
                EmitFormatCons(
                    YRegisterTag,
                    3,
                    null,
                    0,
                    1
                );
                EmitReportConclusion(fallback, defaultText);
            };
        }

        private void EmitReportConclusion(Expr.Call call, Term? prefix)
        {
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            if (prefix is not null)
            {
                owner.EmitConstant(prefix, 0);
            }

            EmitBranchCall(call, owner.lastEmittedLine);
            EmitOwnedRecordHeap(4, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
        }

        private Action<int>? ReadReportProducts(
            Erlang.Pattern.Tuple tuple,
            Expr.List list,
            HashSet<string> bound,
            bool shared
        )
        {
            if (shared)
            {
                if (tuple.Items is not [_, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, var data]
                    || !DistinctBindings(left, right) || bound.Contains(left.Name) || bound.Contains(right.Name))
                {
                    return null;
                }

                if (data is Erlang.Pattern.Variable value && !bound.Contains(value.Name) && DistinctBindings(value, left, right)
                    && ReadComputedReport(
                        list,
                        left,
                        right,
                        value
                    ) is { } computed)
                {
                    return computed;
                }

                IReadOnlyList<Erlang.Pattern> extra = data is Erlang.Pattern.Tuple nested ? nested.Items : new Erlang.Pattern[] { data };
                if (extra.Count < 1 || extra.Any(IsWildcard) || extra.Count + 2 >= FirstReservedXRegister || !IndependentVariables(extra, left, right)
                    || extra.Cast<Erlang.Pattern.Variable>().Any(item => bound.Contains(item.Name))
                    || list.Items.Count != extra.Count + 2)
                {
                    return null;
                }

                Erlang.Pattern.Variable[] inputs = [left, right, .. extra.Cast<Erlang.Pattern.Variable>()];
                if (ReadNamedResults(list, inputs.Select(item => item.Name).ToArray()) is not { } keys)
                {
                    return null;
                }

                return miss =>
                {
                    if (data is Erlang.Pattern.Tuple)
                    {
                        owner.Op(IsTuple, LabelTag, miss);
                        owner.Operand(YRegisterTag, 0);
                        owner.Op(TestArity, LabelTag, miss);
                        owner.Operand(YRegisterTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, extra.Count);
                    }

                    EmitOwnedRecordHeap(5 * keys.Length, 2);
                    if (data is Erlang.Pattern.Tuple)
                    {
                        for (int i = 0; i < extra.Count; i++)
                        {
                            owner.EmitTuplePart(
                                0,
                                i,
                                i == 0 ? 0 : i + 1,
                                YRegisterTag
                            );
                        }
                    }

                    int tail = -1;
                    for (int i = keys.Length - 1; i >= 0; i--)
                    {
                        int slot = i switch
                        {
                            0 => 1,
                            1 => 1,
                            2 => 0,
                            _ => i - 1
                        };
                        int sourceTag = i == 0 || i == 2 && data is Erlang.Pattern.Variable ? YRegisterTag : XRegisterTag;
                        owner.EmitTupleHeader(XRegisterTag, 2, slot);
                        owner.LiteralOperand(keys[i]);
                        owner.Operand(sourceTag, slot);
                        int destination = i < 2 ? 0 : slot;
                        EmitFormatCons(
                            XRegisterTag,
                            slot,
                            tail < 0 ? null : XRegisterTag,
                            tail,
                            destination
                        );
                        tail = destination;
                    }
                };
            }

            if (ReadFreshRecordFields(tuple, bound, out _) is not { } columns
                || columns.Count + 1 != tuple.Items.Count)
            {
                return null;
            }

            var pairs = new List<(Term? Name, int First)>();
            int column = 1;
            foreach (var item in list.Items)
            {
                int start = column - 1;
                if (item is not Expr.Tuple { Items: [var key, Expr.Variable field] })
                {
                    return null;
                }

                Term? literal = null;
                if (key is Expr.Variable source && columns.TryGetValue(source.Name, out int k) && k == column)
                {
                    column++;
                }
                else if (!TryFoldSourceConstant(key, out literal))
                {
                    return null;
                }

                if (!columns.TryGetValue(field.Name, out int index) || index != column++)
                {
                    return null;
                }

                pairs.Add((literal, start));
            }

            if (column != tuple.Items.Count)
            {
                return null;
            }

            return _ =>
            {
                EmitOwnedRecordHeap(5 * pairs.Count, 0);
                for (int index = 0; index < columns.Count; index++)
                {
                    owner.EmitTuplePart(
                        3,
                        index + 1,
                        index,
                        YRegisterTag
                    );
                }

                int tail = -1;
                foreach (var (name, slot) in pairs.AsEnumerable().Reverse())
                {
                    if (name is null)
                    {
                        owner.EmitTagMatchTuple(slot, (XRegisterTag, slot), (XRegisterTag, slot + 1));
                    }
                    else
                    {
                        EmitMatchedPair(name, slot, slot);
                    }

                    EmitFormatCons(
                        XRegisterTag,
                        slot,
                        tail < 0 ? null : XRegisterTag,
                        tail,
                        slot
                    );
                    tail = slot;
                }
            };
        }

        private Action<int>? ReadComputedReport(
            Expr.List list,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable mode,
            Erlang.Pattern.Variable value
        )
        {
            if (list.Items is not [
                Expr.Tuple { Items: [Expr.Literal a, Expr.Variable first] },
                Expr.Tuple { Items: [Expr.Literal b, Expr.Case { Value: Expr.Variable tested, Clauses: [_, _, .., var last] } choice] },
                Expr.Tuple { Items: [Expr.Literal c, Expr.Call convert] },
                Expr.Tuple { Items: [Expr.Literal d, Expr.Literal e, Expr.Variable raw] }]
                || first.Name != key.Name || tested.Name != mode.Name || raw.Name != value.Name
                || !MatchesVariables(convert.Arguments, value) || !BindActionCall(ref convert)
                || last is not { Guard: null, Patterns: [var any], Body: Expr.Variable unchanged }
                || !IsEffectWildcard(any) || unchanged.Name != mode.Name)
            {
                return null;
            }

            var variants = new SortedDictionary<Term, Term>(Comparer<Term>.Create((x, y) => TermOrder.Compare(x, y, exact: true)));
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer selected }] }
                    || !TryFoldSourceConstant(row.Body, out var text) || !variants.TryAdd(selected, text))
                {
                    return null;
                }
            }

            return _ =>
            {
                var labels = variants.Keys.Reverse().ToDictionary(item => item, _ => Label());
                int otherwise = Label();
                int joined = Label();
                owner.EmitMembershipSelect(1, otherwise, variants.Keys.Select(item => (item, labels[item])));
                foreach (var (item, text) in variants.Reverse())
                {
                    Mark(labels[item]);
                    owner.EmitConstant(text, 3, YRegisterTag);
                    JumpTo(joined);
                }

                Mark(otherwise);
                SaveOutgoingX(1, 3);
                Mark(joined);
                ReloadOutgoingY(0, 0);
                EmitBranchCall(convert, owner.lastEmittedLine);
                EmitOwnedRecordHeap(5 * list.Items.Count + 1, 1);
                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(d.Value);
                owner.LiteralOperand(e.Value);
                owner.Operand(YRegisterTag, 0);
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    null,
                    0,
                    1
                );
                EmitMatchedPair(c.Value, 0);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1,
                    0
                );
                AddField(b.Value, 3);
                AddField(a.Value, 1);
            };

            void AddField(Term field, int slot)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(field);
                owner.Operand(YRegisterTag, slot);
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    0
                );
            }
        }
    }
}
