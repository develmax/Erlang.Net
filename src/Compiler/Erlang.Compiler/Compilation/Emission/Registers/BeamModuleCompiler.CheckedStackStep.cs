using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedStackStep(
            Expr.Call Call,
            Atom Tag,
            int Width,
            Expr.Call Exit,
            Term Position,
            Term Reason
        );

        private CheckedStackStep? ReadCheckedStackStep(Expr.If decision)
        {
            if (decision.Clauses is not [
                { Guard: { } guard, Body: Expr.Call { Arguments: [Expr.Variable projected] } call },
                {
                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.Call { Arguments: [var where, Expr.Tuple { Items: [var cause, Expr.Variable original] }] } exit
                }]
                || owner.ReadRecordTest(guard) is not { Value: Expr.Variable input } check
                || projected.Name != input.Name || original.Name != input.Name
                || !HasOrdinaryClosedTryTarget(call) || !HasOrdinaryClosedTryTarget(exit)
                || !TryFoldSourceConstant(where, out var position) || !TryFoldSourceConstant(cause, out var reason)
                || !NeverReturns(exit, []))
            {
                return null;
            }

            return new(
                call,
                check.Name,
                check.Arity,
                exit,
                position,
                reason
            );
        }
    }
}
