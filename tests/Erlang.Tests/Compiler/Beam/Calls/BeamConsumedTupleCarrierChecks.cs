namespace Erlang.Tests;

internal static class BeamConsumedTupleCarrierChecks
{
    internal const string TestName = "compiler/beam/reuses-a-consumed-tuple-carrier-through-a-calling-continuation";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_consumed_tuple_carrier).
            -export([probe/0, call/2, keep/2, shared/2]).

            call({ok,A,B},P) -> V = id(A), finish(B,V,P);
            call(X,P) -> {reject,X,P}.
            keep({ok,A,B}=T,P) -> V = id(A), {T,finish(B,V,P)}.
            shared({ok,A,B},P) when A =:= P -> finish(B,id(A),P);
            shared(T,P) -> {reject,T,P}.
            finish(B,V,P) -> {B,V,P}.
            id(X) -> X.

            probe() ->
                T = {ok,a,b}, {b,a,p} = call(T,p), {reject,other,p} = call(other,p),
                {T,{b,a,p}} = keep(T,p), {b,a,a} = shared(T,a), {reject,T,c} = shared(T,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_consumed_tuple_carrier",
            source,
            "1dc589ffefb253961b5fece680f6341ad0fe7565ff84a15d02ed16b3635282a6"
        );
    }
}
