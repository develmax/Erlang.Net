namespace Erlang.Tests;

internal static class BeamProjectedLeafComparisonChecks
{
    internal const string TestName = "compiler/beam/projected-exact-comparison-has-no-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projected_leaf_comparison).
            -export([probe/0, exact/2, number/2, retained/2]).

            exact({_,A},B) -> A =:= B.
            number({_,A},B) -> A == B.
            retained({_,A}=T,B) -> {A =:= B,T}.

            probe() ->
                T = {tag,1}, true = exact(T,1), false = exact(T,1.0), true = number(T,1.0),
                {false,T} = retained(T,1.0), {'EXIT',{function_clause,_}} = (catch exact(no,1)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projected_leaf_comparison",
            source,
            "05ce6d3ad52d5a2e424a1023cb56e5ffd5a626ad7fdf363b7638a94197cecd08"
        );
    }
}
