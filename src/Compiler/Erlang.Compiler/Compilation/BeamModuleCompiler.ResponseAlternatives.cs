using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Every normal return must expose the stated tag for its width.
        // Follow only local implementations. A cycle is not a witness
        // for a returning arm and an exception does not supply a value.
        private bool HasCompleteResponseAlternatives(Expr.Call call, params (int Width, Atom Tag)[] expected)
        {
            if (!CanUseEntryTypeFacts() || owner.SourceModule?.DeclaredNifs is { Count: > 0 }
                || expected.Length == 0 || expected.Select(row => row.Width).Distinct().Count() != expected.Length)
            {
                return false;
            }

            if (HasOrdinaryClosedTryTarget(call)
                && owner.ReadOutcomeRows()?.ReturnsOnlyRows((call.Function, call.Arguments.Count), expected) == true)
            {
                return true;
            }

            var observed = new HashSet<(int Width, Atom Tag)>();
            var seen = new HashSet<(string Name, int Arity)>();
            var pending = new Stack<Expr>();
            pending.Push(call);
            while (pending.TryPop(out var value))
            {
                switch (value)
                {
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom first }, ..] } tuple:
                        observed.Add((tuple.Items.Count, first));
                        break;
                    case Expr.Literal { Value: TupleTerm { Items: [Atom tag, ..] } literal }:
                        observed.Add((literal.Items.Count, tag));
                        break;
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        pending.Push(sequence.Items[^1]);
                        break;
                    case Expr.Block block:
                        pending.Push(block.Body);
                        break;
                    case Expr.Case choice:
                        foreach (var arm in choice.Clauses)
                        {
                            // An identity arm returns the scrutinee, including
                            // the unhandled outcomes of a recursive call.
                            pending.Push(arm is
                            {
                                Patterns: [Erlang.Pattern.Variable name], Body: Expr.Variable returned
                            } && name.Name == returned.Name && !IsWildcard(name)
                                ? choice.Value : arm.Body);
                        }

                        break;
                    case Expr.If conditional:
                        PushResults(conditional.Clauses);
                        break;
                    case Expr.Call exit when owner.IsKnownNonreturningLocalResult(exit):
                        break;
                    case Expr.Call edge when HasOrdinaryClosedTryTarget(edge):
                        var signature = (edge.Function, edge.Arguments.Count);
                        if (seen.Add(signature))
                        {
                            PushResults(localFunctions[signature].Clauses);
                        }
                        break;
                    default:
                        return false;
                }
            }

            return observed.SetEquals(expected);

            void PushResults(IReadOnlyList<Clause> rows)
            {
                foreach (var row in rows)
                {
                    pending.Push(row.Body);
                }
            }
        }
    }
}
