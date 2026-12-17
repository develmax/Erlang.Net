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
            "a53247921ff0e1b9a80a57c000a46f64ea2ad08571115234b1b8fa79dc46a73f"
        );
    }
}
