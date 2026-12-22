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
            "b71bef0d592f0be752414ef0e9fdb779e95c3eaf202f1281904348b1360bd6f8"
        );
    }
}
