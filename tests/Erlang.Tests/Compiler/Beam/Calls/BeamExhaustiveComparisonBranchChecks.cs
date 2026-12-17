namespace Erlang.Tests;

internal static class BeamExhaustiveComparisonBranchChecks
{
    internal const string TestName = "compiler/beam/folds-dead-comparison-values-into-branches";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_exhaustive_comparison_branch).
            -export([probe/0, branch/2, observed/2, shared/3]).

            branch(A,B) ->
                V = A == B, case V of true -> same; false -> different end.
            observed(A,B) ->
                V = A =:= B, R = case V of true -> same; false -> different end, {R,V}.
            shared(A,B,C) ->
                V = A < B, case V andalso C of true -> {yes,V}; false -> {no,V} end.

            probe() ->
                same = branch(1,1.0), different = branch(a,b),
                {different,false} = observed(1,1.0), {same,true} = observed(x,x),
                {yes,true} = shared(1,2,true), {no,true} = shared(1,2,false),
                {no,false} = shared(2,1,true),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_exhaustive_comparison_branch",
            source,
            "3267a326a7a9a2528f00c1041c9362c08a7228e8788704a732af5a6bec98cf71"
        );
    }
}
