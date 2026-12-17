namespace Erlang.Tests;

internal static class BeamInitializedCallArgumentChecks
{
    internal const string TestName = "compiler/beam/forwards-an-initialized-call-argument";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_initialized_call_argument).
            -export([probe/0, pass/2, keep/2, fallback/2]).

            pass(X,P) -> V = id(X), use(V,P).
            keep(X,P) -> V = id(X), {use(V,P),X,V}.
            fallback(X,P) -> V = id(X), case V of {ok,A} -> use(A,P); _ -> {other,X,P} end.
            id(X) -> X.
            use(A,B) -> {A,B}.

            probe() ->
                {x,p} = pass(x,p), {{x,p},x,x} = keep(x,p),
                {v,p} = fallback({ok,v},p), {other,no,p} = fallback(no,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_initialized_call_argument",
            source,
            "bfa0806f2fb7da2d333c1b0e94e1e720c4c074808a122fffc0e46d106c90ef1d"
        );
    }
}
