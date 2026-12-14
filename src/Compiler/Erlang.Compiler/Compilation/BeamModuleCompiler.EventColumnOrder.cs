using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedEventVariant(
            Clause Row,
            Erlang.Pattern.Tuple Shape,
            Atom Tag,
            int Column,
            Atom? Key,
            int PairField,
            string[] Fields,
            int[] Positions,
            EventRecord? Record,
            Erlang.Pattern.Variable State
        );

        private sealed class DelayedEventFailures(GeneralEmitter emitter)
        {
            private readonly List<(int Label, Action Emit)> actions = [];

            public int Add(Action emit)
            {
                int label = emitter.Label();
                actions.Add((label, emit));

                return label;
            }

            public void Finish()
            {
                foreach (var (label, emit) in actions)
                {
                    emitter.Mark(label);
                    emit();
                }
            }
        }

        // Group disjoint constructors by width. A group can either have a
        // single nested pair pattern or an atom column with distinct keys.
        // Only project fields common to that column's decision tree.
        private bool TryEmitProjectedEventVariants(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 2
                || function.Clauses[0].Patterns[0] is not Erlang.Pattern.Tuple outer || !HasTupleTag(outer, out var marker))
            {
                return false;
            }

            int column = Array.FindIndex(outer.Items.ToArray(), item => item is Erlang.Pattern.Tuple);
            if (column <= 0)
            {
                return false;
            }

            var rows = new List<ProjectedEventVariant>();
            EventRecord? required = null;
            Action? fallback = null;
            foreach (var row in function.Clauses)
            {
                if (row.Guard is not null)
                {
                    return false;
                }

                var names = row.Patterns.SelectMany(Semantics.Variables).ToArray();
                var record = ReadEventRecord(row.Patterns[1]);
                var state = record?.Alias ?? row.Patterns[1] as Erlang.Pattern.Variable;
                if (names.Distinct(StringComparer.Ordinal).Count() != names.Length || state is null || IsWildcard(state)
                    || record is not null && required is not null && (!record.Tag.Equals(required.Tag) || record.Count != required.Count))
                {
                    return false;
                }

                required ??= record;
                if (row.Patterns[0] is not Erlang.Pattern.Tuple head)
                {
                    if (!ReferenceEquals(row, function.Clauses[^1]) || record is null
                        || ReadEventRecord(row.Patterns[0]) is not { Alias: { } alias, Fields.Count: 0 } first
                        || !first.Tag.Equals(marker) || first.Count != outer.Items.Count
                        || row.Body is not Expr.Sequence
                        {
                            Items: [Expr.Call
                            {
                                Arguments: [Expr.RecordAccess read,
                            var format, Expr.List { Tail: null, Items: [Expr.Variable eventValue] }]
                            } report,
                            Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable result] }]
                        }
                        || result.Name != state.Name || eventValue.Name != alias.Name || !ReadsCapturedRecord(read, record)
                        || !TryResolveOrdinaryCallTarget(report, out _) || !TryFoldSourceConstant(format, out var text))
                    {
                        return false;
                    }

                    fallback = () =>
                    {
                        EmitDetailRecordTest(
                            1,
                            record.Count,
                            record.Tag,
                            failure
                        );
                        EmitFrameAllocation(2, 1, ConsHeapWords);
                        SaveOutgoingX(1, 0);
                        EmitWindowSingleton(XRegisterTag, 0, 2);
                        owner.EmitTuplePart(1, read.Index, 0);
                        owner.EmitConstant(text, 1);
                        EmitBranchCall(report, location);
                        EmitProjectedEventReply(reply.Value, 1);
                    };
                    continue;
                }

                if (head.Items.Count != outer.Items.Count || !HasTupleTag(head, out var tag) || !tag.Equals(marker)
                    || head.Items.Where((_, index) => index != 0 && index != column).Any(item => !IsWildcard(item))
                    || head.Items[column] is not Erlang.Pattern.Tuple inner || !HasTupleTag(inner, out var variant))
                {
                    return false;
                }

                Atom? key = null;
                int keyColumn = -1;
                int pairField = -1;
                var fields = new List<string>();
                var positions = new List<int>();
                for (int index = 1; index < inner.Items.Count; index++)
                {
                    var pattern = inner.Items[index];
                    if (IsWildcard(pattern))
                    {
                        continue;
                    }

                    if (pattern is Erlang.Pattern.Literal { Value: Atom value } && key is null)
                    {
                        keyColumn = index;
                        key = value;
                    }
                    else if (pattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }
                        && fields.Count == 0 && DistinctBindings(a, b))
                    {
                        pairField = index;
                        fields.Add(a.Name);
                        fields.Add(b.Name);
                    }
                    else if (pattern is Erlang.Pattern.Variable variable && pairField < 0)
                    {
                        positions.Add(index);
                        fields.Add(variable.Name);
                    }
                    else
                    {
                        return false;
                    }
                }

                if ((key is null) != (pairField >= 0) || fields.Count is not (0 or 2))
                {
                    return false;
                }

                rows.Add(new(
                    row,
                    inner,
                    variant,
                    keyColumn,
                    key,
                    pairField,
                    fields.ToArray(),
                    positions.ToArray(),
                    record,
                    state
                ));
            }

            if (required is null || !rows.Any(row => row.PairField >= 0) || !rows.Any(row => row.Positions.Length != 0))
            {
                return false;
            }

            var groups = rows.GroupBy(row => row.Shape.Items.Count).OrderBy(group => group.Key).ToArray();
            var branches = new Dictionary<Clause, Action>(ReferenceEqualityComparer.Instance);
            var cold = new DelayedEventFailures(this);
            foreach (var group in groups)
            {
                var positions = group.FirstOrDefault(row => row.Positions.Length != 0)?.Positions ?? [];
                if (group.Any(row => !row.Tag.Equals(group.First().Tag) || row.Column != group.First().Column
                        || row.Positions.Length != 0 && !row.Positions.SequenceEqual(positions))
                    || group.Select(row => row.Key).Distinct().Count() != group.Count())
                {
                    return false;
                }

                foreach (var row in group)
                {
                    Action? emit = row.PairField >= 0 ? ReadPairedEventGuard(row)
                        : ReadProjectedEventEffect(row, cold)
                            ?? ReadSharedCallbackEvent(row, cold)
                            ?? ReadReleasedProjectionEvent(row, cold)
                            ?? ReadComputedCallbackEvent(row, cold);
                    if (emit is null)
                    {
                        return false;
                    }

                    branches.Add(row.Row, emit);
                }
            }

            var lifted = new Dictionary<Clause, List<string>>(ReferenceEqualityComparer.Instance);
            int miss = fallback is null ? failure : Label();
            int[] targets = groups.Select(_ => Label()).ToArray();
            EmitDetailRecordTest(
                0,
                outer.Items.Count,
                marker,
                failure
            );
            owner.EmitTuplePart(0, column, 2);
            owner.EmitTupleArityDispatch(miss, groups.Select((group, i) => (group.Key, targets[i])).ToArray(), 2);
            for (int index = groups.Length - 1; index >= 0; index--)
            {
                var group = groups[index];
                var first = group.First();
                Mark(targets[index]);
                owner.EmitTuplePart(2, 0, 3);
                owner.EmitAtomTest(3, first.Tag.Name, miss);
                if (first.PairField >= 0)
                {
                    owner.EmitTuplePart(2, first.PairField, 2);
                    EmitTupleArityGuard(2, 2, miss);
                    Emit(first);
                    continue;
                }

                int[] positions = group.FirstOrDefault(row => row.Positions.Length != 0)?.Positions ?? [];
                int selector = positions.Length == 0 ? 2 : 3;
                owner.EmitTuplePart(2, first.Column, selector);
                if (positions.Length != 0)
                {
                    owner.EmitTuplePart(2, positions[0], 4);
                    owner.EmitTuplePart(2, positions[1], 2);
                }

                var ordered = group.OrderBy(row => row.Key!, MapKeyOrder).ToArray();
                if (ordered.Length == 1)
                {
                    owner.EmitAtomTest(selector, first.Key!.Name, miss);
                    Emit(first);
                }
                else
                {
                    var labels = ordered.Select(_ => Label()).ToArray();
                    EmitAtomMatrixSelection(selector, miss, ordered.Select((item, i) => (item.Key!, labels[i])));
                    for (int i = ordered.Length - 1; i >= 0; i--)
                    {
                        Mark(labels[i]);
                        Emit(ordered[i]);
                    }
                }
            }

            if (fallback is not null)
            {
                Mark(miss);
                fallback();
            }

            cold.Finish();

            // beam_core_to_ssa:group_value/3 sorts annotated groups by the
            // leading clause. umatch_list/3 then visits groups and alternatives
            // with foldr. Within a clause, visit fun expressions in body order.
            // The lifted work list reverses this order on emission. A declared
            // function reference occupies a lambda index but adds no definition.
            int ordinal = 0;
            foreach (var width in rows.GroupBy(row => row.Shape.Items.Count).Reverse())
            {
                foreach (var row in width.Reverse())
                {
                    foreach (string name in lifted[row.Row])
                    {
                        owner.coreDefinitionOrdinals[name] = ordinal++;
                    }
                }
            }

            return true;

            void Emit(ProjectedEventVariant variant)
            {
                if (variant.Record is { } record)
                {
                    EmitDetailRecordTest(
                        1,
                        record.Count,
                        record.Tag,
                        failure
                    );
                }

                int before = owner.closures.Count;
                branches[variant.Row]();
                lifted.Add(
                    variant.Row,
                    owner.closures.Skip(before)
                    .Where(item => item.General is not null && ReferenceEquals(item.LexicalOwner, function))
                    .Select(item => item.Name).ToList()
                );
            }
        }

        private void EmitProjectedEventReply(Term tag, int frame)
        {
            EmitOwnedRecordHeap(3, frame == 0 ? 2 : 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(frame == 0 ? XRegisterTag : YRegisterTag, frame == 0 ? 1 : frame - 1);
            if (frame == 0)
            {
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }
            else
            {
                owner.EmitFrameReturn(frame);
            }
        }

        private static int? ProjectedEventInput(Expr value, EventRecord record) =>
            value is Expr.RecordAccess read && ReadsCapturedRecord(read, record) ? read.Index
            : value is Expr.Variable input && record.Fields.TryGetValue(input.Name, out int field) ? field : null;

        private static bool IsProjectedUpdate(Expr.RecordUpdate update, EventRecord record) =>
            update.Name == record.Tag.Name && update.Arity == record.Count
            && update.Value is Expr.Variable state && state.Name == record.Alias?.Name;

        private Action? ReadPairedEventGuard(ProjectedEventVariant row)
        {
            if (row.Record is not { } state || row.Fields is not [var left, var right])
            {
                return null;
            }

            Expr condition;
            Expr yes;
            Expr no;
            if (row.Row.Body is Expr.Case decision && ReadBooleanBranches(decision, out var accept, out var reject))
            {
                condition = decision.Value;
                yes = accept;
                no = reject;
            }
            else if (row.Row.Body is Expr.If
            {
                Clauses: [
                { Guard: { } guard, Body: var positive },
                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var negative }]
            })
            {
                condition = guard;
                yes = positive;
                no = negative;
            }
            else
            {
                return null;
            }

            if (condition is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable a, Right: Expr.Literal x },
                    Right: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable b, Right: Expr.Literal y }
                }
                || a.Name != left || b.Name != right || no is not Expr.Tuple { Items: [Expr.Literal skipped, Expr.Variable same] }
                || same.Name != row.State.Name || yes is not Expr.Sequence
                {
                    Items: [_, _, _,
                    Expr.Tuple
                    {
                        Items: [Expr.Literal reply, Expr.RecordUpdate
                        {
                            Fields: [
                                { Index: var field, Value: Expr.Variable selected }]
                        } update]
                    }]
                } body
                || !IsProjectedUpdate(update, state))
            {
                return null;
            }

            bool closeFirst = body.Items[0] is Expr.Call;
            if (body.Items[closeFirst ? 0 : 2] is not Expr.Call { Arguments: [var old] } release
                || body.Items[closeFirst ? 1 : 0] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable value,
                    Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } make
                }
                || body.Items[closeFirst ? 2 : 1] is not Expr.Call
                {
                    Arguments: [
                    var destination, Expr.Variable objectName, Expr.Fun { SelfName: null } callback]
                } effect
                || !BindOnce(row.Row.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal), value)
                || !TryResolveOrdinaryCallTarget(release, out _) || !TryResolveOrdinaryCallTarget(make, out _)
                || !TryResolveOrdinaryCallTarget(effect, out _) || first.Name != left || second.Name != right
                || value.Name != objectName.Name || selected.Name != value.Name
                || ProjectedEventInput(old, state) is not int oldField || ProjectedEventInput(destination, state) is not int dest
                || !HasOrderedEventCaptures(
                    row,
                    callback,
                    [value.Name],
                    []
                ))
            {
                return null;
            }

            return () =>
            {
                int skip = Label();
                owner.EmitTuplePart(2, 0, 0);
                owner.Op(IsLess, LabelTag, skip);
                owner.LiteralOperand(x.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTuplePart(2, 1, 2);
                owner.Op(IsLess, LabelTag, skip);
                owner.LiteralOperand(y.Value);
                owner.Operand(XRegisterTag, 2);
                var at = location;
                if (closeFirst)
                {
                    EmitFrameAllocation(3, 3);
                    SaveOutgoingX(0, 0);
                    SaveOutgoingX(2, 1);
                    SaveOutgoingX(1, 2);
                    owner.EmitTuplePart(1, oldField, 0);
                    at = EmitBranchCall(release, at);
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(0, 0);
                    ClearDetailSlots(1);
                    EmitRangeTrim(1, 2);
                }
                else
                {
                    EmitFrameAllocation(3, 2);
                    EmitFrameInitialization(0, 1);
                    SaveOutgoingX(1, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                }

                at = EmitBranchCall(make, at);
                owner.EmitClosureAllocation(0, 1, 1);
                EmitOrderedCapture(callback, 2);
                EmitSavedRecordField(1, dest, 1);
                SaveOutgoingX(0, 0);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                at = EmitBranchCall(effect, at);
                if (!closeFirst)
                {
                    EmitSavedRecordField(1, oldField, 0);
                    EmitBranchCall(release, at);
                }

                EmitOwnedRecordHeap(state.Count + 4, 0);
                EmitStackRecordUpdate(
                    state.Count,
                    1,
                    true,
                    (field, YRegisterTag, 0, 0)
                );
                EmitMatchPair(reply.Value);
                owner.EmitFrameReturn(2);
                Mark(skip);
                EmitProjectedEventReply(skipped.Value, 0);
            };
        }

        private static bool HasOrderedEventCaptures(
            ProjectedEventVariant row,
            Expr.Fun callback,
            string[] extraNames,
            string[] expected
        )
        {
            if (callback.SelfName is not null || callback.Clauses.Count == 0
                || callback.Clauses[0].Patterns.Count + expected.Length > BeamWire.MaximumArity)
            {
                return false;
            }

            var scope = row.Row.Patterns.SelectMany(Semantics.Variables).Concat(extraNames)
                .Distinct(StringComparer.Ordinal).ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);

            return ClosureCaptures.Capture(callback, scope).Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expected);
        }

        private void EmitEventCapture(
            Expr.Fun callback,
            int destination,
            int tag,
            params (string Name, int Tag, int Register)[] values
        )
        {
            var previous = variables;
            var previousOrder = entryCaptureOrder;
            variables = values.Where(item => item.Tag == YRegisterTag).ToDictionary(item => item.Name, item => item.Register);
            entryCaptureOrder = values.Select((item, index) => (item.Name, index)).ToDictionary(item => item.Name, item => item.index);
            EmitGeneralClosure(
                callback,
                heapChecked: true,
                destination: destination,
                destinationTag: tag,
                captureRegisters: values.Where(item => item.Tag == XRegisterTag).ToDictionary(item => item.Name, item => item.Register)
            );
            variables = previous;
            entryCaptureOrder = previousOrder;
        }
    }
}
