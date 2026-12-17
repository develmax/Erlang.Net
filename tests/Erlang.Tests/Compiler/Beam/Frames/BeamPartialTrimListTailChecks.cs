namespace Erlang.Tests;

internal static class BeamPartialTrimListTailChecks
{
    internal const string TestName = "compiler/beam/reuses-cons-tail-scratch-before-a-single-frame-trim";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_partial_trim_list_tail).
            -export([probe/0, tail/2, saved/2, retry/2]).

            tail([H|T],P) -> V = id(H), finish(T,V,P).
            saved([H|T]=L,P) -> V = id(H), {finish(T,V,P),L,T}.
            retry(L,P) ->
                V = id(P), case L of [H|T] -> finish(T,H,V); _ -> {L,P,V} end.
            finish(T,H,P) -> {T,H,P}.
            id(X) -> X.

            probe() ->
                {t,h,p} = tail([h|t],p), {{t,h,p},[h|t],t} = saved([h|t],p),
                {[],p,p} = retry([],p), {t,h,p} = retry([h|t],p), {other,p,p} = retry(other,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_partial_trim_list_tail",
            source,
            "81ce2f78230d9b50d40898835fa9d4fc1ed8e76d340c8f30f176014f3a056648"
        );
    }
}
