namespace Erlang.Tests;

internal static class BeamRetiredConsClearChecks
{
    internal const string TestName = "compiler/beam/clears-a-retired-cons-field-on-its-own-path";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retired_cons_clear).
            -export([probe/0, consume/2, keep/2, duplicate/2]).

            consume([H|T],X) -> V = id(H), {id(T),V,X};
            consume(T,X) -> {T,id(X)}.
            keep([H|T],X) -> V = id(H), {id(T),V,X,H}.
            duplicate([H|T],X) -> V = id(H), {id(T),V,X,T}.
            id(X) -> X.

            probe() ->
                {[b],a,x} = consume([a,b],x), {[],x} = consume([],x),
                {other,x} = consume(other,x), {t,h,x,h} = keep([h|t],x),
                {t,h,x,t} = duplicate([h|t],x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retired_cons_clear",
            source,
            "0699aa37a6b70cb949a452e83410d2264b3e35910d59f2f5dbac7869e54ff8da"
        );
    }
}
