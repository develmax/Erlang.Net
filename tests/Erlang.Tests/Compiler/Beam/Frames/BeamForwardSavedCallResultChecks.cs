namespace Erlang.Tests;

internal static class BeamForwardSavedCallResultChecks
{
    internal const string TestName = "compiler/beam/forwards-guarded-call-result-before-an-independent-collector";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_forward_saved_call_result).
            -export([probe/0, collect/2, kept/2, branch/2, joined/2]).

            collect(X,P) -> V = id(X), case V of {ok,A} -> [{A,P}]; _ -> [] end.
            kept(X,P) -> V = id(X), case V of {ok,A} -> {[{A,P}],V}; _ -> {[],V} end.
            branch(X,P) -> V = id(X), case V of {ok,A} when P > 0 -> [{A,P}]; _ -> no end.
            joined(X,P) -> V = id(X), R = case V of {ok,A} -> [A]; _ -> [] end, {R,V,P}.
            id(X) -> X.

            probe() ->
                T = {ok,v}, [{v,p}] = collect(T,p), [] = collect(bad,p), {[{v,p}],T} = kept(T,p),
                {[],no} = kept(no,p), no = branch(T,0), [{v,1}] = branch(T,1),
                {[v],T,p} = joined(T,p), {[],err,p} = joined(err,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_forward_saved_call_result",
            source,
            "3bc54b85e0efb3ea86029c1f00d5207ecad7fd21380d261d20012331e22bb3f2"
        );
    }
}
