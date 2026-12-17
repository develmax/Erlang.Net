namespace Erlang.Tests;

internal static class BeamReturnedTupleCaptureChecks
{
    internal const string TestName = "compiler/beam/captures-a-returned-tuple-before-its-forward-check";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_returned_tuple_capture).
            -export([probe/0, checked/2, fallback/2, retained/2]).

            checked(X,P) -> R = id(X), {ok,V} = R, {id(V),R,P}.
            fallback(X,P) ->
                case id(X) of {ok,V}=R -> {R,id(V),P}; Other -> {Other,P} end.
            retained(X,P) ->
                R = id(X), case R of {yes,V} -> {R,V,P}; _ -> {bad,R,X,P} end.
            id(V) -> V.

            probe() ->
                T = {ok,v}, {v,T,p} = checked(T,p), {T,v,p} = fallback(T,p),
                {no,p} = fallback(no,p), {bad,T,T,p} = retained(T,p),
                {'EXIT',{{badmatch,x},_}} = (catch checked(x,p)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_returned_tuple_capture",
            source,
            "374375ea45fe3c50407379175e97d0044c04f4f7d4acc8a03f39ef93406c5a3c"
        );
    }
}
