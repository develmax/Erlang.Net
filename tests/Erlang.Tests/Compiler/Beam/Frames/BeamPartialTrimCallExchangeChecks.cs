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
            "504126b55716939a1a1f4b0a5e80ea25436208198b57b94c97d42e07e5fcff36"
        );
    }
}
