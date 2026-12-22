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
            "c810b9b207227397f62e801c033b4bb4467cbb37e9af5157814cba467a6687f1"
        );
    }
}
