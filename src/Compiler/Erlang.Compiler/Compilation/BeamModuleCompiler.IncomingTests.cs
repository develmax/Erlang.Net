using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A private entry is reached through direct calls only. A test
        // can be removed if every incoming edge supplies a literal of
        // that type or forwards an argument guarded on that edge.
        private bool ProvesEntryConjunction(FunctionDefinition function, Clause clause)
        {
            if (clause.Guard is not Expr.Binary { Operator: ErlangOperators.AndAlso } guard
                || !HasUnconditionalParameters(clause) || !CanEmitClosedTryTuple(function)
                || function.IsInlineFailure || owner.SourceModule?.DeclaredNifs is { Count: > 0 })
            {
                return false;
            }

            var checks = new List<(int Index, string Predicate)>();
            foreach (var term in ReadConjuncts(guard))
            {
                if (term is not Expr.Call { Function: AutoImportNames.IsInteger or AutoImportNames.IsAtom } test
                    || ReadEntryTypeGuard(clause, test) is not { } input)
                {
                    return false;
                }

                checks.Add((input.Register, test.Function));
            }

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) => caller.Clauses.Any(row => ReferenceEquals(row.Body, call))
                    && checks.All(check => call.Arguments[check.Index] switch
                    {
                        Expr.Literal { Value: Atom } => check.Predicate == AutoImportNames.IsAtom,
                        Expr.Literal { Value: Integer } => check.Predicate == AutoImportNames.IsInteger,
                        Expr.Variable => HasGuardedArgument(
                            caller,
                            call,
                            check.Index,
                            check.Predicate
                        ),
                        _ => false
                    })
            );
        }
    }
}
