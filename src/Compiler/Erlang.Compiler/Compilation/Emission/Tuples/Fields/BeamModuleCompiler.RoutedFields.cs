using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RoutedState(EventRecord Shape, int Selector, Atom? Mode);

        private static RoutedState? ReadRoutedState(Erlang.Pattern pattern)
        {
            if (pattern is not Erlang.Pattern.Tuple tuple)
            {
                return null;
            }

            int selector = -1;
            Atom? mode = null;
            var fields = tuple.Items.ToArray();
            for (int index = 1; index < fields.Length; index++)
            {
                if (fields[index] is Erlang.Pattern.Literal { Value: Atom key } && mode is null)
                {
                    mode = key;
                    selector = index;
                    fields[index] = new Erlang.Pattern.Variable(VariableScopeNames.Wildcard);
                }
                else if (fields[index] is Erlang.Pattern.Any)
                {
                    fields[index] = new Erlang.Pattern.Variable(VariableScopeNames.Wildcard);
                }
            }

            return ReadEventRecord(new Erlang.Pattern.Tuple(fields)) is { Alias: null } record
                ? new(record, selector, mode) : null;
        }

        private int? ReadRoutedField(EventRecord record, Expr.Call apply)
        {
            return apply.Arguments is [Expr.Variable name] && record.Fields.TryGetValue(name.Name, out int index)
                && TryResolveOrdinaryCallTarget(apply, out _) ? index : null;
        }

        private Action? PlanRoutedLookup(Expr body, EventRecord state, IReadOnlyDictionary<int, int> columns)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call read },
                    Expr.Call effect,
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call convert] }]
                }
                || IsWildcard(name) || state.Fields.ContainsKey(name.Name) || !MatchesVariables(convert.Arguments, name)
                || !TryResolveOrdinaryCallTarget(convert, out _) || ReadRoutedField(state, read) is not int source
                || ReadRoutedField(state, effect) is not int saved)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(columns.Count, 1);
                SaveOutgoingX(columns[saved], 0);
                if (columns[source] != 0)
                {
                    owner.MoveToX0(XRegisterTag, columns[source]);
                }
                var at = EmitBranchCall(read, location);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(effect, at);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 0);
                EmitBranchCall(convert, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            };
        }

        private Action? PlanRoutedComparison(Expr body, EventRecord state, IReadOnlyDictionary<int, int> columns)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call read },
                    Expr.Case
                    {
                        Value: Expr.Call probe,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom token }],
                            Body: Expr.Call explicitAction
                        },
                        {
                            Patterns: [Erlang.Pattern.Variable unused],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable tested, Right: var empty
                            },
                            Body: Expr.Call nonemptyAction
                        },
                        { Guard: null, Patterns: [var skip], Body: Expr.Call emptyAction }]
                    },
                    var output]
                }
                || IsWildcard(name) || state.Fields.ContainsKey(name.Name) || name.Name != tested.Name
                || state.Fields.ContainsKey(unused.Name) || unused.Name == name.Name || !IsEffectWildcard(skip)
                || !TryFoldSourceConstant(empty, out var nil) || nil is not Nil || !TryFoldSourceConstant(output, out var result)
                || ReadRoutedField(state, read) is not int source || ReadRoutedField(state, probe) is not int next
                || ReadRoutedField(state, explicitAction) is not int saved
                || ReadRoutedField(state, nonemptyAction) != saved || ReadRoutedField(state, emptyAction) != saved)
            {
                return null;
            }

            return () =>
            {
                int other = Label();
                int notNil = Label();
                int joined = Label();
                EmitFrameAllocation(columns.Count, 2);
                SaveOutgoingX(columns[next], 0);
                SaveOutgoingX(columns[saved], 1);
                if (columns[source] != 0)
                {
                    owner.MoveToX0(XRegisterTag, columns[source]);
                }
                var at = EmitBranchCall(read, location);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(probe, at);

                // Emit the branch without guessing the result type. The
                // call-result analysis can annotate X0 after local proofs.
                owner.EmitAtomTest(0, token.Name, other);
                EmitSelected(explicitAction);
                JumpTo(joined);
                Mark(other);
                owner.EmitNilTest(YRegisterTag, 0, notNil);
                EmitSelected(emptyAction);
                JumpTo(joined);
                Mark(notNil);
                EmitSelected(nonemptyAction);
                Mark(joined);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn(2);

                void EmitSelected(Expr.Call action)
                {
                    ReloadOutgoingY(1, 0);
                    EmitFrameInitialization(0, 2);
                    EmitBranchCall(action, at);
                }
            };
        }

        // A full fallback row in the same column allows the first state
        // projections to be shared. Reuse X1 only on the final read. The
        // outer identifier is dead on both outgoing edges here.
        private Action<int>? PlanRoutedPair(
            RoutedState specific,
            Expr first,
            RoutedState fallback,
            Expr second
        )
        {
            if (specific.Mode is not { } key || fallback.Mode is not null)
            {
                return null;
            }

            int[] fields = specific.Shape.Fields.Values.Concat(fallback.Shape.Fields.Values)
                .Append(specific.Selector).Distinct().Order().ToArray();
            if (fields.Length < 2 || fields.Length >= FirstReservedXRegister)
            {
                return null;
            }

            var columns = new Dictionary<int, int>();
            for (int i = 0; i < fields.Length; i++)
            {
                columns.Add(fields[i], i == 0 ? 0 : i == fields.Length - 1 ? 1 : i + 1);
            }
            if (PlanRoutedLookup(first, specific.Shape, columns) is not { } match
                || PlanRoutedComparison(second, fallback.Shape, columns) is not { } rest)
            {
                return null;
            }

            return failed =>
            {
                int general = Label();
                EmitDetailRecordTest(
                    1,
                    specific.Shape.Count,
                    specific.Shape.Tag,
                    failed
                );
                foreach (int field in fields)
                {
                    owner.EmitTuplePart(1, field, columns[field]);
                }
                owner.EmitAtomTest(columns[specific.Selector], key.Name, general);
                match();
                Mark(general);
                rest();
            };
        }

        private Action? PlanRoutedThreshold(Expr body, EventRecord state)
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple pair],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.Greater, Left: Expr.Variable input, Right: Expr.Literal { Value: Integer floor }
                            },
                            Body: Expr.Call yes
                        },
                        { Guard: null, Patterns: [var skip], Body: Expr.Call no }]
                    }, var output]
                }
                || !IsEffectWildcard(skip) || !TryFoldSourceConstant(output, out var result)
                || FindProjectedBinding(pair.Items, 0) is not int column || pair.Items[column] is not Erlang.Pattern.Variable value
                || value.Name != input.Name || state.Fields.ContainsKey(input.Name)
                || ReadRoutedField(state, read) is not int source || ReadRoutedField(state, yes) is not int saved
                || ReadRoutedField(state, no) != saved)
            {
                return null;
            }

            return () =>
            {
                int other = Label();
                int done = Label();
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(1, source, 0);
                var at = EmitBranchCall(read, location);
                EmitSavedRecordField(0, saved, 1);
                EmitTupleArityGuard(0, pair.Items.Count, other);
                owner.EmitTuplePart(0, column, 0);
                owner.Op(IsLess, LabelTag, other);
                owner.LiteralOperand(floor);
                owner.Operand(XRegisterTag, 0);
                EmitAction(yes);
                JumpTo(done);
                Mark(other);
                EmitAction(no);
                Mark(done);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn(1);

                void EmitAction(Expr.Call action)
                {
                    EmitFrameInitialization(0, 1);
                    owner.MoveToX0(XRegisterTag, 1);
                    EmitBranchCall(action, at);
                }
            };
        }
    }
}
