namespace Erlang.Tests;

internal static class BeamTerminalClosureCaptureChecks
{
    internal const string TestName = "compiler/beam/keeps-terminal-closure-captures-in-call-result-register";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_closure_capture).
            -export([probe/0, capture/1, retained/2, changed/2]).

            capture(A) -> X = id(A), fun() -> X end.
            retained(A,B) -> X = id(A), F = fun() -> {X,B} end, {F,A}.
            changed(A,B) -> X = id(A), Y = id(B), fun() -> {Y,X} end.
            id(X) -> {result,X}.

            probe() ->
                F = capture(q), {result,q} = F(), {G,a} = retained(a,b),
                {{result,a},b} = G(), H = changed(a,b), {{result,b},{result,a}} = H(),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_closure_capture",
            source,
            "a2d3b737eb725536a4e2fb0fef4d78398ab876ccbc7d90c84db5dcf84c981d12"
        );
    }
}
