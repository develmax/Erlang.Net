using Erlang.Compiler;
using Id = (string Module, string Name, int Arity);

/// <summary>
/// Find cycles of statically bound tail calls across the closed compiler sources.
/// A call whose result is still needed (including a pending exception handler)
/// must finish before the caller can continue. Only the selected receive arm,
/// try-of continuation and unprotected catch arms are tail positions.
/// </summary>
internal sealed class PassTailCalls
{
    private readonly Dictionary<Id, HashSet<Id>> edges = new();
    private readonly HashSet<(Id From, Id To)> transfers = new();
    private readonly HashSet<Id> entries = new();

    internal PassTailCalls(
        IEnumerable<ModuleDefinition> modules,
        HashSet<Id> reachable,
        Func<ModuleDefinition, string?, string, int, string> resolve
    )
    {
        foreach (var module in modules)
        {
            foreach (var function in module.DeclaredFunctions)
            {
                Id id = (module.Name, function.Name, function.Arity);
                if (!reachable.Contains(id))
                {
                    continue;
                }

                var targets = new HashSet<Id>();
                edges.Add(id, targets);
                foreach (var clause in function.Clauses)
                {
                    Visit(clause.Body, false);
                }

                void Visit(Expr expression, bool callback)
                {
                    switch (expression)
                    {
                        case Expr.List { Items: [Expr.Variable or Expr.Literal], Tail: Expr.Call next }:
                            // Self recursion under a cons needs a pending head,
                            // even when it is outside a receive callback.
                            Visit(next, true);
                            break;
                        case Expr.Call call:
                            int arity = call.Arguments.Count;
                            string owner = resolve(
                                module,
                                call.Module,
                                call.Function,
                                arity
                            );
                            Id target = (owner, call.Function, arity);
                            if (reachable.Contains(target) && (id != target || callback))
                            {
                                targets.Add(target);
                            }

                            break;
                        case Expr.Sequence sequence:
                            Visit(sequence.Items.Last(), callback);
                            break;
                        case Expr.Block block:
                            Visit(block.Body, callback);
                            break;
                        case Expr.Binary { Operator: "andalso" or "orelse" } test:
                            Visit(test.Right, callback);
                            break;
                        case Expr.Case choice:
                            foreach (var arm in choice.Clauses)
                            {
                                Visit(arm.Body, callback);
                            }

                            break;
                        case Expr.If conditional:
                            foreach (var arm in conditional.Clauses)
                            {
                                Visit(arm.Body, callback);
                            }

                            break;
                        case Expr.Try { After: null } attempt:
                            foreach (var arm in attempt.Clauses.Concat(attempt.Catches))
                            {
                                Visit(arm.Body, callback);
                            }

                            break;
                        case Expr.Receive receive:
                            foreach (var arm in receive.Clauses)
                            {
                                Visit(arm.Body, true);
                            }

                            if (receive.After is not null)
                            {
                                Visit(receive.After, true);
                            }

                            break;
                    }
                }
            }
        }

        foreach (var (caller, targets) in edges)
        {
            foreach (var target in targets)
            {
                if (Reaches(target, caller))
                {
                    transfers.Add((caller, target));
                    entries.Add(caller);
                    entries.Add(target);
                }
            }
        }
    }

    internal bool HasEntry(Id id) => entries.Contains(id);

    internal bool Transfers(Id from, Id to) => transfers.Contains((from, to));

    private bool Reaches(Id start, Id goal)
    {
        var seen = new HashSet<Id>();
        var remaining = new Stack<Id>();
        remaining.Push(start);
        while (remaining.TryPop(out var current))
        {
            if (current == goal)
            {
                return true;
            }

            if (seen.Add(current))
            {
                foreach (var next in edges[current])
                {
                    remaining.Push(next);
                }
            }
        }

        return false;
    }
}
