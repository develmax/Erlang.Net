namespace Erlang.Tests;

internal static class BeamUnchangedCallSpillChecks
{
    internal const string TestName = "compiler/beam/removes-unchanged-register-spills-before-calls";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_unchanged_call_spill).
            -export([probe/0, spill/2, changed/2, keep/2]).

            spill(X,Y) -> A = X, R = id({X,Y}), {A,R}.
            changed(X,Y) -> A = id(X), R = id({A,Y}), {X,R,A}.
            keep(X,Y) -> R = id({X,Y}), {X,Y,R}.
            id(X) -> {r,X}.

            probe() ->
                {x,{r,{x,y}}} = spill(x,y), {x,{r,{{r,x},y}},{r,x}} = changed(x,y),
                {x,y,{r,{x,y}}} = keep(x,y),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_unchanged_call_spill",
            source,
            "bd031bee0b82bdf5f5e8cc19bba6e90625734f272aec1b7a8d2fce25ec81d865"
        );
    }
}
