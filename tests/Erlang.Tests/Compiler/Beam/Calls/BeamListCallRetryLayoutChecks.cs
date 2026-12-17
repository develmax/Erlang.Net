namespace Erlang.Tests;

internal static class BeamListCallRetryLayoutChecks
{
    internal const string TestName = "compiler/beam/places-owned-list-retries-after-checked-calls";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_list_call_retry_layout).
            -export([probe/0, retry/2, keep/2, distinct/1]).

            retry([H|T], P) ->
                case id(H) of first -> {first,lists:reverse(T)}; second -> {second,T}; _ -> P end;
            retry([],P) -> {empty,P};
            retry(_,P) -> P.
            keep([H|T]=L, P) ->
                case id(H) of first -> {lists:reverse(T),L}; _ -> {L,P} end.
            distinct(L) -> list_to_atom(L).
            id(V) -> V.

            probe() ->
                {first,[b,a]} = retry([first,a,b],p), {second,[a]} = retry([second,a],p),
                p = retry([other],p), {empty,p} = retry([],p), p = retry(bad,p),
                {[b,a],[first,a,b]} = keep([first,a,b],x), {[other],p} = keep([other],p),
                probe = distinct("probe"),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_list_call_retry_layout",
            source,
            "406c5928df5445ef4eaa7f6735a880816fb36bddd6b66e35a3c518aea85a6408",
            "lists"
        );
    }
}
