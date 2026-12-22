namespace Erlang.Tests;

internal static class BeamCoalescedTaggedGuardChecks
{
    internal const string TestName = "compiler/beam/coalesces-tuple-shape-and-dead-tag-checks";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_coalesced_tagged_guard).
            -export([probe/0, check/1, fail/1, tag/1]).

            check(T) when is_tuple(T), tuple_size(T) =:= 2, element(1,T) =:= yes -> element(2,T);
            check(_) -> no.
            fail({yes,A}) -> A;
            fail({_,_}) -> tag;
            fail(_) -> shape.
            tag({Name,V}) when Name =:= yes -> {Name,V};
            tag({Name,_}) -> {wrong,Name};
            tag(_) -> no.

            probe() ->
                a = check({yes,a}), no = check({no,a}), no = check({yes}), no = check(bad),
                tag = fail({no,x}), shape = fail({yes}), a = fail({yes,a}),
                {yes,a} = tag({yes,a}), {wrong,no} = tag({no,b}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_coalesced_tagged_guard",
            source,
            "47f4a7eee85ae1029b727e5b3cc603c9155343be86a2e112a858386c3f8cbaac"
        );
    }
}
