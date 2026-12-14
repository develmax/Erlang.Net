using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasDominatingRecordInput(
            FunctionDefinition function,
            int input,
            string name,
            int arity
        )
        {
            if (HasProvenRecordInput(
                function,
                input,
                name,
                arity
            ))
            {
                return true;
            }

            return !owner.IsDeclaredNative((function.Name, function.Arity)) && HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, invocation) =>
            {
                if (invocation.Arguments[input] is not Expr.Variable variable
                    || caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, invocation)) is not { } clause)
                {
                    return false;
                }

                foreach (var sequence in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Sequence>())
                {
                    foreach (var preceding in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(preceding).Any(child => ReferenceEquals(child, invocation)))
                        {
                            break;
                        }
                        if (RequiresShape(preceding) && LocalFunctionEntries.Walk(sequence).Any(child => ReferenceEquals(child, invocation)))
                        {
                            return true;
                        }
                    }
                }

                return false;

                bool RequiresShape(Expr expression) => expression switch
                {
                    Expr.RecordAccess { Value: Expr.Variable source } read =>
                        source.Name == variable.Name && read.Name == name && read.Arity == arity,
                    Expr.Match match => RequiresShape(match.Value),
                    Expr.Call call when TryResolveOrdinaryCallTarget(call, out _) => call.Arguments.Any(RequiresShape),
                    Expr.If { Clauses: [{ Guard: Expr.RecordAccess test }, { Body: var otherwise }] } =>
                        RequiresShape(test) && RequiresShape(otherwise),
                    _ => false
                };
            }
            );
        }
    }
}
