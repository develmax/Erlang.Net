using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Integer? ReadShiftedNatural(Expr expression) => expression switch
        {
            Expr.Literal { Value: Integer integer } when integer.Value >= 0 => integer,
            Expr.Binary
            {
                Operator: ErlangOperators.ShiftLeft, Left: Expr.Literal { Value: Integer basis },
                Right: Expr.Literal { Value: Integer shift }
            } when basis.Value >= 0 && shift.Value >= 0 && shift.Value < System.Numerics.BitOperations.Log2((ulong)long.MaxValue) + 1 =>
                new Integer(basis.Value << (int)shift.Value),
            _ => null
        };
    }
}
