namespace Erlang.Tests;

internal static class BeamDisplacedBranchCallArgumentChecks
{
    internal const string TestName = "compiler/beam/reuses-expired-call-argument-across-branch-continuations";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_displaced_branch_call_argument).
            -export([probe/0, split/3, retry/3, bypass/3]).

            split(A,B,Flag) ->
                V = id(A), case Flag of true -> {id(B),V}; false -> {V,id(B)} end.
            retry(A,B,Flag) ->
                V = id(A), case Flag of true -> {id(B),V}; false -> {A,V,B} end.
            bypass(A,B,Flag) ->
                V = case Flag of true -> id(A); false -> B end, {V,id(B),A}.
            id(X) -> {r,X}.

            probe() ->
                {{r,b},{r,a}} = split(a,b,true), {{r,a},{r,b}} = split(a,b,false),
                {a,{r,a},b} = retry(a,b,false), {b,{r,b},a} = bypass(a,b,false),
                {{r,a},{r,b},a} = bypass(a,b,true),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_displaced_branch_call_argument",
            source,
            "8694792f8c04d167c9d566133378fa61fade8f460b7cc11929756e614c8f5715"
        );
    }
}
