namespace Erlang.Tests;

internal static class BeamPartialTrimCallExchangeChecks
{
    internal const string TestName = "compiler/beam/exchanges-call-result-before-redundant-single-slot-trim";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_partial_trim_call_exchange).
            -export([probe/0, exchange/2, scratch/2, crossed/2]).

            exchange(A,B) -> V = id(A), pair(B,V).
            scratch(A,B) -> V = id(A), W = {V,B}, pair(W,V).
            crossed(A,B) -> V = id(A), W = id(B), pair(W,V).
            pair(A,B) -> {A,B}.
            id(X) -> {r,X}.

            probe() ->
                {b,{r,a}} = exchange(a,b), {{{r,a},b},{r,a}} = scratch(a,b),
                {{r,b},{r,a}} = crossed(a,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_partial_trim_call_exchange",
            source,
            "b8d39ee4a97d7ce1b1dc4058e4947fad7df6df279dcaf8e05319f1b7750cdf5e"
        );
    }
}
