namespace Erlang.Tests;

internal static class BeamGcBifCallArgumentChecks
{
    internal const string TestName = "compiler/beam/keeps-gc-bif-in-final-call-argument";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_gc_bif_call_argument).
            -export([probe/0, final/2, saved/2, checked/2]).

            final(X,Y) -> use(X,Y+1).
            saved(X,Y) -> V = Y+1, {use(X,V),V,Y}.
            checked(X,Y) when is_integer(Y),Y > 0 -> use(X,Y+1);
            checked(X,Y) -> {bad,X,Y}.
            use(A,B) -> {A,B}.

            probe() ->
                N = 1 bsl 90, M = N+1, {x,M} = final(x,N), {{x,M},M,N} = saved(x,N),
                {bad,x,no} = checked(x,no), {x,2} = checked(x,1),
                {'EXIT',{badarith,_}} = (catch final(x,no)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_gc_bif_call_argument",
            source,
            "d984aedf4006f65967a419cdefe2fe87c91c03286f19801326f971f7157b61da"
        );
    }
}
