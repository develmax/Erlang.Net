namespace Erlang.Tests;

internal static class BeamSingleLiveBranchTrimChecks
{
    internal const string TestName = "compiler/beam/trims-owned-branch-with-one-retained-result";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_single_live_branch_trim).
            -export([probe/0, trim/2, saved/2, retained/2]).

            trim(X,P) ->
                V = id(X), case V of {ok,R} -> {id(P),R}; _ -> V end.
            saved(X,P) ->
                V = id(X), case V of {ok,R} -> {id(P),R,V}; _ -> {P,V} end.
            retained(X,P) ->
                V = id(X), case V of {ok,R} -> {id(R),V,P,X}; _ -> X end.
            id(V) -> V.

            probe() ->
                T = {ok,x}, {p,x} = trim(T,p), bad = trim(bad,p), {p,x,T} = saved(T,p),
                {p,bad} = saved(bad,p), {x,T,p,T} = retained(T,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_single_live_branch_trim",
            source,
            "d223e13798a00f7a9be181c6e57fa0180719d6966419d908d1ad28eef36c1ecd"
        );
    }
}
