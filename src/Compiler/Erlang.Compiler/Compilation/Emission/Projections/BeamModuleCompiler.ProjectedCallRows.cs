using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedCallTest(int Index, Atom[] Keys);

        private sealed record ProjectedCallRow(
            List<ProjectedCallTest> Tests,
            int[] Arguments,
            Term Constant,
            Expr.Call Build,
            Expr.Call Finish
        );

        private ProjectedCallRow? ReadProjectedCallRow(Clause clause, Atom tag, int arity)
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, ..] } tuple],
                    Body: Expr.Call { Arguments: [Expr.Call { Arguments: [var fixedValue, Expr.List { Tail: null } list] } build] } finish
                }
                || !tag.Equals(key) || tuple.Items.Count != arity || !AttributeLiteral.TryNormalizeConstant(fixedValue, out var constant)
                || !TryResolveOrdinaryCallTarget(build, out _) || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return null;
            }

            var bindings = new Dictionary<string, int>(StringComparer.Ordinal);
            var tests = new List<ProjectedCallTest>();
            for (int i = 1; i < tuple.Items.Count; ++i)
            {
                var field = tuple.Items[i];
                if (field is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    tests.Add(new(i, [atom]));
                }
                else if (field is not Erlang.Pattern.Variable parameter || !IsWildcard(parameter) && !bindings.TryAdd(parameter.Name, i))
                {
                    return null;
                }
            }

            if (clause.Guard is not null)
            {
                if (clause.Guard is not Expr.GuardAlternatives { Items: [Expr.Binary { Left: Expr.Variable selector }, ..] }
                    || !bindings.TryGetValue(selector.Name, out int index)
                    || ReadNumericGuardChoices(clause.Guard, (Erlang.Pattern.Variable)tuple.Items[index]) is not { } choices
                    || choices.Any(term => term is not Atom) || choices.Distinct().Count() != choices.Length)
                {
                    return null;
                }

                tests.Add(new(index, choices.Cast<Atom>().OrderBy(value => value, Comparer<Atom>.Create(CompareAtoms)).ToArray()));
            }

            var arguments = new List<int>();
            foreach (var item in list.Items)
            {
                if (item is not Expr.Variable value || !bindings.TryGetValue(value.Name, out int field))
                {
                    return null;
                }

                arguments.Add(field);
            }

            return new(
                tests,
                arguments.ToArray(),
                constant,
                build,
                finish
            );
        }

        private bool HasTupleAliasEntry(FunctionDefinition function, Atom tag, int arity) =>
            !owner.IsDeclaredNative((function.Name, 1)) && HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
            {
                if (call.Arguments[0] is not Expr.Variable input)
                {
                    return false;
                }

                return caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                    && row.Patterns.Any(pattern => pattern is AliasPattern
                    {
                        Left: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, ..] } tuple,
                        Right: Erlang.Pattern.Variable alias
                    } && input.Name == alias.Name && !IsWildcard(alias) && key.Equals(tag) && tuple.Items.Count == arity));
            }
            );

        private bool TryEmitProjectedCallRows(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 1 || function.Clauses.Count < 3
                || function.Clauses[0].Patterns is not [Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, ..]
                } tuple]
                || function.Clauses[0].Body is not Expr.Call { Arguments: [Expr.Call] })
            {
                return false;
            }

            var rows = new List<ProjectedCallRow>();
            foreach (var clause in function.Clauses)
            {
                if (ReadProjectedCallRow(clause, tag, tuple.Items.Count) is not { } row)
                {
                    return false;
                }
                rows.Add(row);
            }
            if (rows[^1].Tests.Count != 0 || rows.SkipLast(1).Any(row => row.Tests.Count == 0)
                || !HasTupleAliasEntry(function, tag, tuple.Items.Count))
            {
                return false;
            }

            // Merge only positive facts common to every edge reaching a
            // row. Failure bypasses a repeated leading test of the same key.
            var known = new Dictionary<int, Atom>?[rows.Count];
            known[0] = [];
            var edges = new List<(ProjectedCallTest Test, int Miss)>[rows.Count];
            for (int i = 0; i < rows.Count; ++i)
            {
                if (known[i] is not { } incoming)
                {
                    return false;
                }

                var facts = new Dictionary<int, Atom>(incoming);
                edges[i] = [];
                foreach (var test in rows[i].Tests)
                {
                    if (facts.TryGetValue(test.Index, out var prior))
                    {
                        if (!test.Keys.Contains(prior))
                        {
                            return false;
                        }
                        continue;
                    }

                    int miss = i + 1;
                    while (miss < rows.Count && rows[miss].Tests.FirstOrDefault() is { } first
                        && first.Index == test.Index && first.Keys.All(key => test.Keys.Contains(key)))
                    {
                        ++miss;
                    }
                    if (miss >= rows.Count)
                    {
                        return false;
                    }

                    edges[i].Add((test, miss));
                    if (known[miss] is { } previous)
                    {
                        known[miss] = previous.Where(pair => facts.TryGetValue(pair.Key, out var match) && match.Equals(pair.Value))
                            .ToDictionary(pair => pair.Key, pair => pair.Value);
                    }
                    else
                    {
                        known[miss] = new(facts);
                    }
                    if (test.Keys is [var only])
                    {
                        facts[test.Index] = only;
                    }
                }
            }

            int deferred = -1;
            if (edges[^2] is [{ Test: var late }] && rows.All(row => !row.Arguments.Contains(late.Index))
                && !edges.SkipLast(2).SelectMany(row => row).Any(edge => edge.Test.Index == late.Index))
            {
                deferred = late.Index;
            }

            var registers = rows.SelectMany(row => row.Arguments).Concat(edges.SelectMany(row => row.Select(edge => edge.Test.Index)))
                .Where(index => index != deferred).Distinct().Order().Select((index, i) => (index, register: i + 1))
                .ToDictionary(field => field.index, field => field.register);
            foreach (var field in registers)
            {
                owner.EmitTuplePart(0, field.Key, field.Value);
            }
            if (deferred >= 0)
            {
                registers.Add(deferred, 0);
            }

            var targets = new int[rows.Count];
            int cursor = owner.nextLabel;
            for (int i = 0; i < rows.Count; ++i)
            {
                if (i != 0)
                {
                    targets[i] = cursor++;
                }
                cursor += edges[i].Count(edge => edge.Test.Keys.Length > 1);
            }
            for (int i = 0; i < rows.Count; ++i)
            {
                if (i != 0)
                {
                    Mark(Label());
                }
                foreach (var (test, miss) in edges[i])
                {
                    int input = registers[test.Index];
                    if (input == 0)
                    {
                        owner.EmitTuplePart(0, test.Index, 0);
                    }
                    if (test.Keys is [var key])
                    {
                        owner.EmitAtomTest(input, key.Name, targets[miss]);
                    }
                    else
                    {
                        int ok = Label();
                        owner.EmitMembershipSelect(input, targets[miss], test.Keys.Select(atom => ((Term)atom, ok)));
                        Mark(ok);
                    }
                }

                var row = rows[i];
                int[] sources = row.Arguments.Select(index => registers[index]).ToArray();
                EmitFrameAllocation(sources.DefaultIfEmpty(-1).Max() + 1, 0, ConsHeapWords * sources.Length);
                int? tail = null;
                for (int j = sources.Length - 1; j >= 0; --j)
                {
                    int target = j == 0 ? 1 : 0;
                    EmitBranchCons(() => owner.Operand(XRegisterTag, sources[j]), tail, target);
                    tail = target;
                }
                if (!tail.HasValue)
                {
                    owner.EmitConstant(Nil.Value, 1);
                }
                owner.EmitConstant(row.Constant, 0);
                var at = EmitBranchCall(row.Build, location);
                EmitBranchTail(row.Finish, 0, at);
            }

            return true;
        }
    }
}
