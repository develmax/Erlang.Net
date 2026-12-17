namespace Erlang.Tests;

internal static class BeamAdjacentCopyReturnChecks
{
    internal const string TestName = "compiler/beam/shares-adjacent-frameless-copy-returns-by-final-label";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_adjacent_copy_return).
            -export([probe/0, shared/3, different/3]).

            shared(A,B,C) -> case A of left -> B; right -> B; _ -> C end.
            different(A,B,C) -> case A of left -> B; right -> C; _ -> A end.

            probe() ->
                b = shared(left,b,c), b = shared(right,b,c), c = shared(other,b,c),
                b = different(left,b,c), c = different(right,b,c), other = different(other,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_adjacent_copy_return",
            source,
            "1c8f1a017a865ba1133cc18742dca6e3417a28b86ec5f9222374039c03d8e096"
        );
    }
}
