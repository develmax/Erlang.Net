using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedTagAction(Expr.Call Call, Term? Prefix, int Position);

        private sealed record ProjectedTagColumn(
            int Width,
            SortedDictionary<Atom, ProjectedTagAction> Projections,
            SortedDictionary<Atom, Term> Constants,
            ProjectedTagAction Default
        );

        private bool TryEmitProjectedTagActions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses.Count < 7
                || function.Clauses[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable input] } fallback
                || ReadProjectedTagAction(fallback.Body, [input]) is not { } other)
            {
                return false;
            }

            var rows = new SortedDictionary<int, List<Clause>>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause.Patterns is not [Erlang.Pattern.Tuple { Items.Count: >= 2 } tuple])
                {
                    return false;
                }

                int width = tuple.Items.Count;
                if (!rows.TryGetValue(width, out var group))
                {
                    group = [];
                    rows.Add(width, group);
                }

                group.Add(clause);
            }

            if (rows.Count < 2)
            {
                return false;
            }

            List<ProjectedTagColumn> columns = [];
            foreach (var (width, group) in rows)
            {
                if (group.Count < 3 || group[^1].Patterns[0] is not Erlang.Pattern.Tuple untagged
                    || !IndependentVariables(untagged.Items.Where(p => !IsEffectWildcard(p)))
                    || ReadProjectedTagAction(group[^1].Body, untagged.Items) is not { } miss)
                {
                    return false;
                }

                // A value can replace the input only on a complete arity branch.
                // An atom guard may fail, so that branch retains the original tuple.
                if (miss.Position == 0
                    ? group[^1].Guard is not { } check || !IsDirectStateBif(check, AutoImportNames.IsAtom, ((Erlang.Pattern.Variable)untagged.Items[0]).Name)
                    : group[^1].Guard is not null)
                {
                    return false;
                }

                var column = new ProjectedTagColumn(
                    width,
                    new SortedDictionary<Atom, ProjectedTagAction>(AtomDispatchOrder),
                    new SortedDictionary<Atom, Term>(AtomDispatchOrder),
                    miss
                );
                foreach (var row in group.SkipLast(1))
                {
                    if (row.Guard is not null || row.Patterns[0] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, ..] } arm
                        || !IndependentVariables(arm.Items.Skip(1).Where(p => !IsEffectWildcard(p))))
                    {
                        return false;
                    }

                    if (miss.Position == 0)
                    {
                        if (!TryFoldSourceConstant(row.Body, out var constant) || !column.Constants.TryAdd(key, constant))
                        {
                            return false;
                        }
                    }
                    else if (ReadProjectedTagAction(row.Body, arm.Items) is not { } action
                        || action.Position != miss.Position || !column.Projections.TryAdd(key, action))
                    {
                        return false;
                    }
                }

                columns.Add(column);
            }

            if (owner.ReadProjectedArgumentType((function.Name, function.Arity), 0) != TupleTypeBits)
            {
                return false;
            }

            var targets = columns.Select(column => (column.Width, Label: Label())).ToArray();
            int unknown = Label();
            owner.EmitKnownTupleArities(unknown, targets);
            for (int i = columns.Count - 1; i >= 0; i--)
            {
                Mark(targets[i].Label);
                EmitProjectedTagColumn(columns[i], unknown);
            }

            Mark(unknown);
            EmitProjectedTagAction(other);

            return true;
        }

        private ProjectedTagAction? ReadProjectedTagAction(Expr body, IReadOnlyList<Erlang.Pattern> items)
        {
            if (body is not Expr.Call call || !BindActionCall(ref call))
            {
                return null;
            }

            Term? prefix = null;
            string name;
            if (call.Arguments is [Expr.Variable forwarded])
            {
                name = forwarded.Name;
            }
            else if (call.Arguments is [var leading, Expr.List { Tail: null, Items: [Expr.Variable only] }]
                && TryFoldSourceConstant(leading, out var constant))
            {
                prefix = constant;
                name = only.Name;
            }
            else
            {
                return null;
            }

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is Erlang.Pattern.Variable item && !IsWildcard(item) && item.Name == name)
                {
                    return new ProjectedTagAction(call, prefix, i);
                }
            }

            return null;
        }

        private void EmitProjectedTagColumn(ProjectedTagColumn column, int unknown)
        {
            owner.EmitTuplePart(0, 0, 1);
            int miss = Label();
            if (column.Default.Position == 0)
            {
                var literals = column.Constants.Select(row => (row.Key, row.Value, Target: Label())).ToArray();
                EmitAtomMatrixSelection(1, miss, literals.Select(row => (row.Key, row.Target)));
                foreach (var literal in literals.Reverse())
                {
                    Mark(literal.Target);
                    owner.EmitLiteralReturn(literal.Value);
                }

                Mark(miss);
                owner.Op(IsAtom, LabelTag, unknown);
                owner.Operand(XRegisterTag, 1);
                owner.MoveToX0(XRegisterTag, 1);
            }
            else
            {
                owner.EmitTuplePart(0, column.Default.Position, 0);
                List<(Atom Key, int Target)> choices = [];
                List<(ProjectedTagAction Action, int Target)> exits = [];
                foreach (var (key, action) in column.Projections)
                {
                    // The first sorted key owns the location of a shared call exit.
                    int index = exits.FindIndex(exit => exit.Action.Call.Module == action.Call.Module
                        && exit.Action.Call.Function == action.Call.Function
                        && (exit.Action.Prefix is null && action.Prefix is null
                            || exit.Action.Prefix is { } left && action.Prefix is { } right
                                && TermOrder.Compare(left, right, exact: true) == 0));
                    if (index < 0)
                    {
                        index = exits.Count;
                        exits.Add((action, Label()));
                    }

                    choices.Add((key, exits[index].Target));
                }

                EmitAtomMatrixSelection(1, miss, choices);
                for (int i = exits.Count - 1; i >= 0; i--)
                {
                    Mark(exits[i].Target);
                    EmitProjectedTagAction(exits[i].Action);
                }

                Mark(miss);
            }

            EmitProjectedTagAction(column.Default);
        }

        private void EmitProjectedTagAction(ProjectedTagAction action)
        {
            if (action.Prefix is { } prefix)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
                owner.EmitConstant(prefix, 0);
            }

            EmitPreparedTail(action.Call, default);
        }
    }
}
