namespace Erlang.Tests;

internal static class BeamInteriorPreCallSlotChecks
{
    internal const string TestName = "compiler/beam/promotes-interior-projection-before-first-call";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_interior_pre_call_slot).
            -export([probe/0, interior/3, kept/3, live/3]).

            interior(A,{tag,B,C},P) -> V = id(B), {id(C),A,V,P}.
            kept(A,{tag,B,C}=T,P) -> V = id(B), {id(C),A,V,P,T}.
            live(A,{tag,B,C},P) -> V = id(B), {id(C),A,V,P,B,C}.
            id(X) -> X.

            probe() ->
                T = {tag,b,c}, {c,a,b,p} = interior(a,T,p),
                {c,a,b,p,T} = kept(a,T,p), {c,a,b,p,b,c} = live(a,T,p),
                {'EXIT',{function_clause,_}} = (catch interior(a,invalid,p)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_interior_pre_call_slot",
            source,
            "02893fb7715057a43c368d5bef53ee390f4ff4552efb482fb436fc20003d1a26"
        );
    }
}
