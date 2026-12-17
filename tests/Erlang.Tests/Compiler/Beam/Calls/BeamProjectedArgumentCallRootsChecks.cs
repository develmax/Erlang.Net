namespace Erlang.Tests;

internal static class BeamProjectedArgumentCallRootsChecks
{
    internal const string TestName = "compiler/beam/clears-only-dead-stack-roots-after-projected-call-arguments";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projected_argument_call_roots).
            -export([probe/0, forward/2, retained/2, split/3]).

            forward({a,A,B},X) -> V = id(X), use(A,B,V).
            retained({a,A,B}=T,X) -> V = id(X), {use(A,B,V),T}.
            split({a,A,_},{b,_,B},X) -> V = id(X), use(B,A,V).
            use(A,B,C) -> {A,B,C}.
            id(X) -> X.

            probe() ->
                T = {a,1,2}, {1,2,x} = forward(T,x), {{1,2,x},T} = retained(T,x),
                {4,1,x} = split(T,{b,3,4},x), {'EXIT',{function_clause,_}} = (catch forward(bad,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projected_argument_call_roots",
            source,
            "610d5318033bb80044556097f5934738bdb30937a315792d84e068cb7211c18e"
        );
    }
}
