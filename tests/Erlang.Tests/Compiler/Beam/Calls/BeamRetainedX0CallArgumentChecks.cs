namespace Erlang.Tests;

internal static class BeamRetainedX0CallArgumentChecks
{
    internal const string TestName = "compiler/beam/keeps-saved-call-result-in-x0-through-literal-arguments";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retained_x0_call_argument).
            -export([probe/0, saved/1, changed/2, retained/1]).

            saved(X) -> V = id(X), call(V,first,last).
            changed(X,Y) -> V = id(X), call(id(Y),first,V).
            retained(X) -> V = id(X), {call(V,first,last),V}.
            call(A,B,C) -> {A,B,C}.
            id(X) -> {r,X}.

            probe() ->
                R = {r,x}, {R,first,last} = saved(x),
                {{r,y},first,R} = changed(x,y), {{R,first,last},R} = retained(x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retained_x0_call_argument",
            source,
            "1bab1a58d9828064fa6cda46cfdbe93da38703e9ba7b6eba577d79148db1dfb0"
        );
    }
}
