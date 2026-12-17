namespace Erlang.Tests;

internal static class BeamClearedStackArgumentSwapChecks
{
    internal const string TestName = "compiler/beam/swaps-call-arguments-with-a-cleared-stack-temporary";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_cleared_stack_argument_swap).
            -export([probe/0, swap/2, keep/2, replace/2]).

            swap(A,B) -> pair(B,A).
            keep(A,B) -> X = pair(B,A), {A,B,X}.
            replace(A,B) -> N = id(B), pair(N,{A,B}).
            id(X) -> X.
            pair(A,B) -> {A,B}.

            probe() ->
                {right,left} = swap(left,right), {a,b,{b,a}} = keep(a,b),
                {b,{a,b}} = replace(a,b), {same,same} = swap(same,same),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_cleared_stack_argument_swap",
            source,
            "2d5ddd82eb7116597fa4a4bb5fa743dec6131b3479c2d203f238da94959b08fa"
        );
    }
}
