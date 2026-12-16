using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ListInputSite(FunctionDefinition Function, int Argument);

        private sealed record ListInputProjection(ListInputSite Target, Clause Row, Expr Argument);

        // Prove a finite per-parameter lattice. Edges can remove elements and wrap a projected
        // head, but cannot manufacture lists outside the closure of the original literals.
        private HashSet<Term>? ReadFiniteListInputs(FunctionDefinition function, int argument)
        {
            var root = new ListInputSite(function, argument);
            var pending = new Queue<ListInputSite>();
            var fanout = new Dictionary<ListInputSite, List<ListInputProjection>>();
            var facts = new Dictionary<ListInputSite, HashSet<Term>>();
            var domain = new HashSet<Term>();
            var queue = new Queue<(ListInputSite Site, Term Value)>();
            Discover(root);
            while (pending.TryDequeue(out var target))
            {
                if (!CanEmitClosedTryTuple(target.Function) || target.Function.IsInlineFailure
                    || !HasOnlyLocalCalls(target.Function, target.Function.Arity,
                        (caller, call) => Connect(target, caller, call)))
                {
                    return null;
                }
            }

            while (queue.Count > 0)
            {
                var (site, value) = queue.Dequeue();
                if (!facts[site].Add(value))
                {
                    continue;
                }

                foreach (var edge in fanout[site])
                {
                    var scope = new Dictionary<string, Term>(StringComparer.Ordinal);
                    var pattern = edge.Row.Patterns[site.Argument];
                    if (!IsDirectivePattern(pattern))
                    {
                        return null;
                    }

                    if (!pattern.Match(value, scope) || ExcludesFiniteInput(edge.Row.Guard, scope))
                    {
                        continue;
                    }

                    if (!AttributeLiteral.TryNormalizeConstant(edge.Argument, out var projected, scope) || !domain.Contains(projected))
                    {
                        return null;
                    }

                    queue.Enqueue((edge.Target, projected));
                }
            }

            return facts[root].Count != 0 ? facts[root] : null;

            void Discover(ListInputSite site)
            {
                if (fanout.TryAdd(site, []))
                {
                    facts.Add(site, []);
                    pending.Enqueue(site);
                }
            }

            bool Connect(ListInputSite target, FunctionDefinition caller, Expr.Call call)
            {
                var source = call.Arguments[target.Argument];
                if (TryFoldSourceConstant(source, out var literal))
                {
                    Term list = literal;
                    while (list is Cons cell)
                    {
                        domain.Add(list);
                        domain.Add(new Cons(cell.Head, Nil.Value));
                        list = cell.Tail;
                    }

                    if (list is not Nil)
                    {
                        return false;
                    }

                    domain.Add(list);
                    queue.Enqueue((target, literal));

                    return true;
                }

                string? name = source switch
                {
                    Expr.Variable variable => variable.Name,
                    Expr.List { Items: [Expr.Variable item], Tail: null } => item.Name,
                    _ => null
                };
                if (name is null)
                {
                    return false;
                }

                foreach (Clause row in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(row, call) || !LocalFunctionEntries.Walk(row.Body).Any(step => ReferenceEquals(step, call)))
                    {
                        continue;
                    }

                    int position = Array.FindIndex(row.Patterns.ToArray(),
                        pattern => Semantics.Variables(pattern).Contains(name, StringComparer.Ordinal));
                    if (position < 0)
                    {
                        // The value comes from inside the body. Only a provably dead branch may
                        // use such an argument, so track a discriminating entry pattern.
                        position = Array.FindIndex(row.Patterns.ToArray(), pattern => pattern is Erlang.Pattern.List or AliasPattern);
                        if (position < 0)
                        {
                            return false;
                        }
                    }

                    var origin = new ListInputSite(caller, position);
                    Discover(origin);
                    fanout[origin].Add(new(target, row, source));

                    return true;
                }

                return false;
            }
        }

        private bool ExcludesFiniteInput(Expr? guard, IReadOnlyDictionary<string, Term> scope) => guard switch
        {
            Expr.GuardAlternatives { Items.Count: > 0 } alternatives =>
                alternatives.Items.All(test => ExcludesFiniteInput(test, scope)),
            Expr.Binary { Operator: ErlangOperators.OrElse } pair =>
                ExcludesFiniteInput(pair.Left, scope) && ExcludesFiniteInput(pair.Right, scope),
            Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: Expr.Literal expected }
                when scope.TryGetValue(tested.Name, out var known) => !known.Equals(expected.Value),
            Expr.Call { DynamicRemote: false, Function: AutoImportNames.IsList, Arguments: [Expr.Variable input] } check
                when scope.TryGetValue(input.Name, out var element) && owner.ResolvesErlangBif(check) => element is not (Cons or Nil),
            _ => false
        };
    }
}
