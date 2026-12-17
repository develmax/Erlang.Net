using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private (Action<int> Emit, Expr.Match Match)? PlanMappedCompletion(
            Expr body,
            EventRecord state,
            HashSet<string> bound
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call read },
                    Expr.Match { Pattern: Erlang.Pattern.Tuple shape, Value: Expr.Call lookup } match,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [Expr.Variable items, Expr.Variable table, Expr.Variable capture]
                        } map
                    },
                    Expr.Call effect,
                    Expr.Tuple { Items: [var head, Expr.Variable returned, var tail] }]
                }
                || FindProjectedBinding(shape.Items, 0) is not int column
                || shape.Items[column] is not Erlang.Pattern.Variable projected
                || !BindOnce(
                    bound,
                    first,
                    projected,
                    result
                )
                || items.Name != projected.Name || capture.Name != first.Name || returned.Name != result.Name
                || !state.Fields.TryGetValue(table.Name, out int context)
                || !TryResolveOrdinaryCallTarget(map, out _) || !TryFoldSourceConstant(head, out var tag)
                || !TryFoldSourceConstant(tail, out var suffix)
                || ReadRoutedField(state, read) is not int source || ReadRoutedField(state, lookup) is not int fields
                || ReadRoutedField(state, effect) is not int final)
            {
                return null;
            }

            return (Emit, match);

            void Emit(int bad)
            {
                EmitGeneralFrame(2, 1, 2);
                SaveOutgoingX(1, 1);
                owner.EmitTuplePart(1, source, 0);
                var at = EmitBranchCall(read, location);
                EmitSavedRecordField(1, fields, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                at = EmitBranchCall(lookup, at);
                // Preserve the unmodified result on both failure edges.
                EmitTupleArityGuard(0, shape.Items.Count, bad);
                owner.EmitTuplePart(0, column, 0);
                EmitSavedRecordField(1, context, 1);
                ReloadOutgoingY(0, 2);
                EmitRangeTrim(1, 1);
                at = EmitBranchCall(map, at);
                EmitSavedRecordField(0, final, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(effect, at);
                EmitOwnedRecordHeap(4, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(suffix);
                owner.EmitFrameReturn(1);
            }
        }

        // Linear calls read one field each. A saved state slot becomes a
        // result slot after loading the last field. Never fold the suffix
        // of an inner cons to nil, even when another cons wraps it.
        private Action? PlanLinearCompletion(Expr body, EventRecord state)
        {
            if (body is not Expr.Sequence { Items: [_, _, .., Expr.Call effect, Expr.Tuple product] steps }
                || ReadRoutedField(state, effect) is not int lastField)
            {
                return null;
            }

            int slots = steps.Count - 2;
            if (slots >= FirstReservedXRegister)
            {
                return null;
            }

            var inputs = new List<(Expr.Call Call, int Source, int Slot)>();
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < slots; i++)
            {
                int slot = i == slots - 1 ? slots - 1 : slots - 2 - i;
                if (steps[i] is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: Expr.Call read }
                    || IsWildcard(variable) || state.Fields.ContainsKey(variable.Name) || !saved.TryAdd(variable.Name, slot)
                    || ReadRoutedField(state, read) is not int source)
                {
                    return null;
                }
                inputs.Add((read, source, slot));
            }

            int wrappers = 0;
            int converted = -1;
            int suffix = -1;
            Expr.Call? convert = null;
            var fields = new List<(int? Slot, Term? Literal)>();
            foreach (var item in product.Items)
            {
                if (item is Expr.Variable name && saved.TryGetValue(name.Name, out int position))
                {
                    fields.Add((position, null));
                }
                else if (TryFoldSourceConstant(item, out var literal))
                {
                    fields.Add((null, literal));
                }
                else
                {
                    Expr value = item;
                    while (value is Expr.List { Items: [var nested], Tail: null })
                    {
                        wrappers++;
                        value = nested;
                    }
                    if (convert is not null || value is not Expr.List
                        {
                            Items: [Expr.Call { Arguments: [Expr.Variable input] } apply], Tail: Expr.Variable tail
                        }
                        || !saved.TryGetValue(input.Name, out converted) || !saved.TryGetValue(tail.Name, out suffix)
                        || !TryResolveOrdinaryCallTarget(apply, out _))
                    {
                        return null;
                    }
                    convert = apply;
                    fields.Add((null, null));
                }
            }
            if (convert is not { } transform || converted == suffix || fields.Any(field => field.Slot == converted))
            {
                return null;
            }

            return () =>
            {
                EmitGeneralFrame(2, 1, slots);
                SaveOutgoingX(1, slots - 1);
                owner.EmitTuplePart(1, inputs[0].Source, 0);
                var at = location;
                for (int i = 0; i < inputs.Count; i++)
                {
                    var action = inputs[i];
                    at = EmitBranchCall(action.Call, at);
                    int next = i + 1 == inputs.Count ? lastField : inputs[i + 1].Source;
                    EmitSavedRecordField(slots - 1, next, 1);
                    SaveOutgoingX(0, action.Slot);
                    owner.MoveToX0(XRegisterTag, 1);
                }
                at = EmitBranchCall(effect, at);
                ReloadOutgoingY(converted, 0);
                EmitFrameInitialization(converted, converted + 1);
                EmitBranchCall(transform, at);
                EmitOwnedRecordHeap((1 + wrappers) * ConsHeapWords + 1 + fields.Count, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, suffix);
                owner.Operand(XRegisterTag, 0);
                for (int i = 0; i < wrappers; i++)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                }
                owner.EmitTupleHeader(XRegisterTag, fields.Count);
                foreach (var field in fields)
                {
                    if (field.Slot is int slot)
                    {
                        owner.Operand(YRegisterTag, slot);
                    }
                    else if (field.Literal is { } literal)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                }
                owner.EmitFrameReturn(slots);
            };
        }

        private sealed record TaggedColumn(
            Atom Tag,
            int Width,
            int Index,
            Erlang.Pattern Field
        )
        {
            internal bool SameColumn(TaggedColumn other) =>
                Tag.Equals(other.Tag) && Width == other.Width && Index == other.Index;
        }

        private static TaggedColumn? ReadTaggedColumn(Erlang.Pattern pattern)
        {
            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] fields }
                || FindProjectedBinding(fields, 1) is not int index)
            {
                return null;
            }

            return new(
                tag,
                fields.Count,
                index,
                fields[index]
            );
        }

        private static bool HasRoutedStateShape(RoutedState state, EventRecord expected) =>
            state.Shape.Tag.Equals(expected.Tag) && state.Shape.Count == expected.Count;

        private static TaggedColumn? ReadRemainingColumn(TaggedColumn id, Erlang.Pattern pattern)
        {
            if (pattern is not Erlang.Pattern.Tuple tuple || tuple.Items.Count != id.Width)
            {
                return null;
            }

            var fields = tuple.Items.ToArray();
            fields[id.Index] = new Erlang.Pattern.Variable(VariableScopeNames.Wildcard);

            return ReadTaggedColumn(new Erlang.Pattern.Tuple(fields)) is { } remaining && remaining.Tag.Equals(id.Tag) ? remaining : null;
        }

        private sealed record RoutedBranch(Atom Key, Action<int, int> Emit);

        private List<RoutedBranch>? ReadRoutedBranches(
            IEnumerable<Clause> clauses,
            TaggedColumn column,
            TaggedColumn inner,
            EventRecord state
        )
        {
            var groups = new SortedDictionary<Atom, List<(RoutedState State, Expr Body)>>(AtomDispatchOrder);
            foreach (var clause in clauses)
            {
                if (clause is not { Guard: null, Patterns: [var message, var data] }
                    || ReadTaggedColumn(message) is not { } envelope || !envelope.SameColumn(column)
                    || ReadTaggedColumn(envelope.Field) is not { Field: Erlang.Pattern.Literal { Value: Atom key } } route
                    || !route.SameColumn(inner)
                    || ReadRoutedState(data) is not { } row || !HasRoutedStateShape(row, state))
                {
                    return null;
                }
                if (!groups.TryGetValue(key, out var alternatives))
                {
                    alternatives = [];
                    groups.Add(key, alternatives);
                }
                alternatives.Add((row, clause.Body));
            }

            var result = new List<RoutedBranch>();
            foreach (var (key, rows) in groups)
            {
                if (rows is [var specific, var general]
                    && PlanRoutedPair(
                        specific.State,
                        specific.Body,
                        general.State,
                        general.Body
                    ) is { } paired)
                {
                    result.Add(new(key, (failed, _) => paired(failed)));
                }
                else if (rows is [var single] && single.State.Mode is { } mode
                    && PlanRoutedThreshold(single.Body, single.State.Shape) is { } emit)
                {
                    result.Add(new(
                        key,
                        (failed, shared) =>
                    {
                        EmitDetailRecordTest(
                            1,
                            state.Count,
                            state.Tag,
                            failed
                        );
                        owner.EmitTuplePart(1, single.State.Selector, 3);
                        owner.EmitAtomTest(3, mode.Name, shared);
                        emit();
                    }
                    ));
                }
                else
                {
                    return null;
                }
            }

            return result.Count >= 2 ? result : null;
        }

        // A scalar prefix, an independent nested selector and a guarded
        // row sharing both columns. Keep the scalar through all failing
        // branches until the final scalar-only row has been considered.
        private bool TryEmitIntersectingColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [var initial, var initialData],
                    Body: Expr.Sequence { Items: [Expr.Call stop, var stopped] }
                },
                ..,
                {
                    Patterns: [Erlang.Pattern.Tuple compound, var guardedData],
                    Guard: Expr.GuardAlternatives
                    {
                        Items: [
                            Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual,
                            Left: Expr.Variable scalar, Right: Expr.Literal selected
                        },
                            Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual,
                            Left: Expr.Variable type, Right: Expr.Literal requested
                        }]
                    },
                    Body: var combined
                },
                { Guard: null, Patterns: [var final, var finalData], Body: var last },
                { Guard: null, Body: var otherwise } fallback]
                || !HasUnconditionalParameters(fallback) || !TryFoldSourceConstant(otherwise, out var defaultResult)
                || ReadTaggedColumn(initial) is not { Field: Erlang.Pattern.Literal first } prefix
                || ReadTaggedColumn(final) is not { Field: Erlang.Pattern.Literal terminal } id || !prefix.SameColumn(id)
                || first.Value.Equals(terminal.Value) || !selected.Value.Equals(terminal.Value)
                || ReadRemainingColumn(id, compound) is not { } envelope
                || compound.Items[id.Index] is not Erlang.Pattern.Variable idName || idName.Name != scalar.Name
                || ReadTaggedColumn(envelope.Field) is not { Field: Erlang.Pattern.Variable typeName } inner || typeName.Name != type.Name
                || ReadRoutedState(initialData) is not { Mode: null } firstState
                || ReadRoutedField(firstState.Shape, stop) is not int exitField || !TryFoldSourceConstant(stopped, out var early)
                || ReadRoutedState(guardedData) is not { Mode: { } mode } guarded
                || !HasRoutedStateShape(firstState, guarded.Shape)
                || ReadRoutedState(finalData) is not { Mode: null } finalState || !HasRoutedStateShape(finalState, guarded.Shape)
                || PlanLinearCompletion(last, finalState.Shape) is not { } complete)
            {
                return false;
            }

            var state = guarded.Shape;
            var bound = new HashSet<string>(state.Fields.Keys, StringComparer.Ordinal);
            if (!BindOnce(bound, idName, typeName) || PlanMappedCompletion(combined, state, bound) is not { } mapped
                || ReadRoutedBranches(
                    function.Clauses.Skip(1).SkipLast(3),
                    envelope,
                    inner,
                    state
                ) is not { } rows)
            {
                return false;
            }

            int testNested = Label();
            int alternatives = Label();
            int confirmed = Label();
            int testScalar = Label();
            int ignored = Label();
            int bad = Label();
            var cases = rows.Select(row => (row.Key, row.Emit, Target: Label())).ToArray();
            EmitDetailRecordTest(
                0,
                id.Width,
                id.Tag,
                ignored
            );
            owner.EmitTuplePart(0, id.Index, 2);
            owner.Op(ExactEqualTest, LabelTag, testNested);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(first.Value);
            EmitDetailRecordTest(
                1,
                state.Count,
                state.Tag,
                testNested
            );
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, exitField, 0);
            EmitBranchCall(stop, location);
            owner.EmitConstant(early, 0);
            owner.EmitFrameReturn(0);

            Mark(testNested);
            owner.EmitTuplePart(0, envelope.Index, 0);
            EmitDetailRecordTest(
                0,
                inner.Width,
                inner.Tag,
                testScalar
            );
            owner.EmitTuplePart(0, inner.Index, 0);
            EmitAtomMatrixSelection(0, alternatives, cases.Select(branch => (branch.Key, branch.Target)));
            foreach (var branch in cases.Reverse())
            {
                Mark(branch.Target);
                branch.Emit(ignored, alternatives);
            }

            Mark(alternatives);
            EmitDetailRecordTest(
                1,
                state.Count,
                state.Tag,
                ignored
            );
            owner.EmitTuplePart(1, guarded.Selector, 3);
            owner.EmitAtomTest(3, mode.Name, testScalar);
            owner.Op(ExactNotEqualTest, LabelTag, confirmed);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(selected.Value);
            owner.Op(ExactEqualTest, LabelTag, testScalar);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(requested.Value);
            Mark(confirmed);
            mapped.Emit(bad);
            Mark(testScalar);
            owner.Op(ExactEqualTest, LabelTag, ignored);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(terminal.Value);
            EmitDetailRecordTest(
                1,
                state.Count,
                state.Tag,
                ignored
            );
            complete();
            Mark(ignored);
            owner.EmitLiteralReturn(defaultResult);
            EmitColumnMatchFailure(
                bad,
                mapped.Match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
