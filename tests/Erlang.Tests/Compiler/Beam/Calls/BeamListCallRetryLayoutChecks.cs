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
            "d1c0714f9cc69f02bfe6a03328cb08a62feb5a9c66560179b41acf9ca0436d14",
            "lists"
        );
    }
}
