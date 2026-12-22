namespace Erlang.Tests;

internal static class BeamGuardProvenLiteralMoveChecks
{
    internal const string TestName = "compiler/beam/removes-literal-moves-proven-by-a-guard";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_guard_proven_literal_move).
            -export([probe/0, exact/1, loose/1, alternate/2]).

            exact(X) when X =:= 1 -> {1,X};
            exact(X) -> {other,X}.
            loose(X) when X == 1 -> {1,X};
            loose(_) -> other.
            alternate(X,Y) when X =:= ok -> {ok,Y};
            alternate(X,Y) -> {X,Y}.

            probe() ->
                {1,1} = exact(1), {other,1.0} = exact(1.0), {1,1.0} = loose(1.0),
                other = loose(no), {ok,y} = alternate(ok,y), {x,y} = alternate(x,y),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_guard_proven_literal_move",
            source,
            "9d7858a9f0f66004972fc96365f5ba04df135bdd6549450d0a8136d9393d2e9d"
        );
    }
}
