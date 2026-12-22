namespace Erlang.Tests;

internal static class BeamCheckedTagZeroFrameFallbackChecks
{
    internal const string TestName = "compiler/beam/delays-a-zero-slot-frame-after-a-checked-tag-fallback";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_tag_zero_frame_fallback).
            -export([probe/0, route/1, observed/1]).

            route({tag,A}) -> id(A);
            route(T) -> id(T), fallback.
            observed({tag,A}=T) -> {id(A),T};
            observed(T) -> id(T), {fallback,T}.
            id(X) -> put(last,X), X.

            probe() ->
                v = route({tag,v}), v = erase(last), fallback = route(other), other = erase(last),
                {v,{tag,v}} = observed({tag,v}), {fallback,no} = observed(no), no = erase(last),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_tag_zero_frame_fallback",
            source,
            "9b2afefc421419459d65972c2451c4103e4ce36f5e463917835fe69f7167a1f9"
        );
    }
}
