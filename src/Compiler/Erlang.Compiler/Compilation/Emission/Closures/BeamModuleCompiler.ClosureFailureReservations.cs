using AstPattern = Erlang.Pattern;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private bool UsesSourceInlining => sourceModule is { AutomaticInlining: true } or { InlineTargets.Count: > 0 };

    private bool HasStableListCallbackOrder =>
        !inlineListFunctions && !automaticCoreInlining && entryTupleAliasesEnabled && OnLoadFunction is null;

    private sealed partial class GeneralEmitter
    {
        private int? ReadCallbackFailureOrdinal(FunctionDefinition lexicalOwner, Expr.Fun selected)
        {
            if (!owner.HasStableListCallbackOrder || selected.SelfName is not null)
            {
                return null;
            }

            // beam_core_to_ssa:translate_fc_args allocates the inlined name
            // after translating the clause bodies. A closed fun can consume
            // a name even if its eventual entry handles the failure itself.
            int counter = 0;
            int? result = null;
            bool foundClause = false;
            foreach (Clause clause in lexicalOwner.Clauses)
            {
                int before = counter;
                if (!Visit(clause.Body, true))
                {
                    return null;
                }

                if (before != counter)
                {
                    if (foundClause)
                    {
                        return null;
                    }

                    foundClause = true;
                }
            }

            return counter > 1 ? result : null;

            bool Visit(Expr expression, bool linear)
            {
                if (expression is Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension
                    or Expr.Receive or Expr.Try { After: not null })
                {
                    // Recursive lowering shares the name counter. Leave such
                    // trees to the plans built while lifting their helpers.
                    return false;
                }

                if (expression is Expr.Fun callback)
                {
                    if (!linear || callback.SelfName is not null)
                    {
                        return false;
                    }

                    foreach (Clause row in callback.Clauses)
                    {
                        if (!Visit(row.Body, callback.Clauses.Count == 1))
                        {
                            return false;
                        }
                    }

                    if (callback.Clauses.Any(row => row.Guard is null && HasUnconditionalParameters(row)))
                    {
                        return true;
                    }

                    if (ReferenceEquals(callback, selected))
                    {
                        result = counter;
                    }

                    counter++;

                    return true;
                }

                bool ordered = linear && expression is Expr.Call { DynamicRemote: false } or Expr.Sequence
                    or Expr.List or Expr.Tuple or Expr.Block or Expr.Match or Expr.Binary;
                foreach (Expr child in LocalFunctionEntries.Children(expression))
                {
                    if (!Visit(child, ordered))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private static bool HasEarlierClosureFailureReservation(
            FunctionDefinition lexicalOwner,
            Expr.Fun selected,
            int ordinal
        )
        {
            if (ordinal != 1 || !HasPartialTupleHead(selected) || lexicalOwner.Clauses is not
                [{ Guard: null, Body: Expr.Sequence sequence } clause])
            {
                return false;
            }

            // The SSA name counter also advances for match_fail in an earlier closed fun.
            // That fun fails at its own entry label after lifting and leaves no failure stub.
            Expr.Fun? prior = null;
            bool found = false;
            foreach (Expr item in sequence.Items)
            {
                Expr expression = item is Expr.Match { Pattern: AstPattern.Variable, Value: var value } ? value : item;
                if (expression is Expr.Fun { CoreOrdinal: 0 } first && prior is null && !found)
                {
                    prior = first;
                }
                else if (prior is not null && (ReferenceEquals(expression, selected)
                    || expression is Expr.Call { DynamicRemote: false } call
                        && call.Arguments.Any(argument => ReferenceEquals(argument, selected))
                        && call.Arguments.All(argument => ReferenceEquals(argument, selected)
                            || argument is Expr.Literal or Expr.Variable)))
                {
                    found = true;
                    break;
                }
            }

            if (!found || prior is null || !HasPartialTupleHead(prior))
            {
                return false;
            }

            int definitions = 0;
            foreach (Expr expression in LocalFunctionEntries.ClauseExpressions([clause]).SelectMany(LocalFunctionEntries.Walk))
            {
                if (expression is Expr.Fun closure)
                {
                    if (!ReferenceEquals(closure, prior) && !ReferenceEquals(closure, selected))
                    {
                        return false;
                    }

                    definitions++;
                }
                else if (expression is Expr.FunctionReference or Expr.ListComprehension or Expr.BinaryComprehension
                    or Expr.MapComprehension or Expr.Try or Expr.Receive or Expr.Maybe or Expr.Apply
                    || expression is Expr.Call { DynamicRemote: true })
                {
                    return false;
                }
            }

            return definitions == 2;

            static bool HasPartialTupleHead(Expr.Fun function) => function.SelfName is null
                && function.Clauses.All(clause => clause is { Guard: null, Patterns: [AstPattern.Tuple] });
        }
    }
}
