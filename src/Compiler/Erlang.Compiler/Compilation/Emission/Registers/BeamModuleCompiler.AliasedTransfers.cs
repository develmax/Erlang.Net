using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Trace a parameter through private forwarding functions. A recursive
        // edge can add no integer except one supplied by a literal predecessor.
        private (long Lower, long Upper)? ReadForwardedColumnBounds(FunctionDefinition function, int column, bool skipImpossible = false)
        {
            if (!CanUseEntryTypeFacts())
            {
                return null;
            }

            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            var pending = new Stack<(string Name, int Arity, int Column)>();
            var explored = new HashSet<(string Name, int Arity, int Column)>();
            pending.Push((function.Name, function.Arity, column));
            long lower = long.MaxValue;
            long upper = long.MinValue;
            while (pending.TryPop(out var node))
            {
                if (!explored.Add(node))
                {
                    continue;
                }

                var signature = (node.Name, node.Arity);
                if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                    || sites.Indirect.Contains(signature) || !sites.Direct.TryGetValue(signature, out var calls))
                {
                    return null;
                }

                foreach (var site in calls)
                {
                    if (skipImpossible && IsUnreachableMeasuredArm(site))
                    {
                        continue;
                    }

                    var value = site.Call.Arguments[node.Column];
                    if (value is Expr.Literal { Value: Integer key }
                        && key.Value >= long.MinValue && key.Value <= long.MaxValue)
                    {
                        lower = Math.Min(lower, (long)key.Value);
                        upper = Math.Max(upper, (long)key.Value);

                        continue;
                    }

                    if (site.InNestedScope || value is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                    {
                        return null;
                    }

                    int input = FindAtomParameter(site.Clause.Patterns, variable.Name);
                    if (input < 0)
                    {
                        return null;
                    }

                    pending.Push((site.Caller.Name, site.Caller.Arity, input));
                }
            }

            return lower <= upper ? (lower, upper) : null;
        }

        private static bool ForwardsOtherColumns(Clause row, int column, Expr.Call tail)
        {
            if (tail.Arguments.Count != row.Patterns.Count)
            {
                return false;
            }

            var parameters = row.Patterns.Where((_, i) => i != column).OfType<Erlang.Pattern.Variable>().ToArray();

            return parameters.Length == row.Patterns.Count - 1 && DistinctBindings(parameters)
                && MatchesVariables(tail.Arguments.Where((_, i) => i != column).ToArray(), parameters);
        }

        private bool TryEmitAliasedTransferTable(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses.Count < 3
                || function.Clauses[^1] is not { Guard: null, Patterns: var fallback, Body: Expr.Call other }
                || !IndependentVariables(fallback))
            {
                return false;
            }

            int column = function.Clauses[0].Patterns.ToList().FindIndex(pattern => pattern is AliasPattern);
            if (column < 0 || ReadForwardedColumnBounds(function, column) is not { } bounds
                || bounds.Lower == bounds.Upper)
            {
                return false;
            }

            var table = new SortedDictionary<Integer, Expr.Call>(
                Comparer<Integer>.Create((a, b) => a.Value.CompareTo(b.Value)));
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Body: Expr.Call { Module: null, DynamicRemote: false } tail }
                    || row.Patterns[column] is not AliasPattern alias || !TryReadPatternAlias(alias, out var name, out var shape)
                    || shape is not Erlang.Pattern.Literal { Value: Integer key }
                    || key.Value < bounds.Lower || key.Value > bounds.Upper
                    || !ForwardsOtherColumns(row, column, tail) || IsWildcard(name)
                    || row.Patterns.OfType<Erlang.Pattern.Variable>().Any(input => input.Name == name.Name)
                    || tail.Arguments[column] is not Expr.Variable kept || kept.Name != name.Name
                    || !entries.ContainsKey((tail.Function, function.Arity)) || !table.TryAdd(key, tail))
                {
                    return false;
                }
            }

            var names = fallback.Cast<Erlang.Pattern.Variable>().Select(input => input.Name).ToArray();
            if (ReadEntryTailConstruction(other, names, allowOrdinary: true) is not { } rejected)
            {
                return false;
            }

            // Equal targets with identical operands share the first branch. Visit
            // destinations in key order, then emit in reverse postorder.
            var layout = table.Values.DistinctBy(tail => tail.Function).Reverse().ToArray();
            var labels = layout.ToDictionary(tail => tail.Function, _ => Label(), StringComparer.Ordinal);
            int miss = Label();
            owner.EmitMembershipSelect(
                column,
                miss,
                table.Select(pair => ((Term)pair.Key, labels[pair.Value.Function])),
                IntegerTypeBits,
                bounds
            );
            foreach (var tail in layout)
            {
                Mark(labels[tail.Function]);
                EmitPreparedTail(tail, location);
            }

            Mark(miss);
            EmitCallArgumentConstructions(rejected.Plan, -1);
            EmitRegisterTailTarget(rejected.Call, rejected.Call.Arguments.Count);

            return true;
        }

        // The final row still owns the incoming registers. Only a selected
        // transition rewrites its matched column before transferring control.
        private Action? ReadForwardedShiftPrefix(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses.Count < 2)
            {
                return null;
            }

            int column = function.Clauses[0].Patterns.ToList().FindIndex(pattern => pattern is Erlang.Pattern.Literal { Value: Atom });
            if (column < 0)
            {
                return null;
            }

            var table = new SortedDictionary<Atom, (Integer State, Expr.Call Tail)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Body: Expr.Call { Module: null, DynamicRemote: false } tail }
                    || row.Patterns[column] is not Erlang.Pattern.Literal { Value: Atom key }
                    || !ForwardsOtherColumns(row, column, tail)
                    || tail.Arguments[column] is not Expr.Literal { Value: Integer state }
                    || !entries.ContainsKey((tail.Function, function.Arity)) || !table.TryAdd(key, (state, tail)))
                {
                    return null;
                }
            }

            return () =>
            {
                var layout = table.Values.DistinctBy(row => (row.State, row.Tail.Function)).Reverse().ToArray();
                var labels = layout.ToDictionary(row => (row.State, row.Tail.Function), _ => table.Count == 1 ? 0 : Label());
                int fallback = Label();
                if (table.Count == 1)
                {
                    owner.EmitAtomTest(column, table.Keys.Single().Name, fallback);
                }
                else
                {
                    owner.EmitMembershipSelect(
                        column,
                        fallback,
                        table.Select(pair => ((Term)pair.Key, labels[(pair.Value.State, pair.Value.Tail.Function)]))
                    );
                }

                foreach (var row in layout)
                {
                    if (table.Count > 1)
                    {
                        Mark(labels[(row.State, row.Tail.Function)]);
                    }

                    owner.EmitConstant(row.State, column);
                    EmitPreparedTail(row.Tail, location);
                }

                Mark(fallback);
            };
        }
    }
}
