namespace Erlang.Tests;

internal static class BeamMapIteratorBranchFrameChecks
{
    internal const string TestName = "compiler/beam/owns-map-iterator-fallback-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_map_iterator_branch_frame).
            -export([probe/0, choose/1, build/1, skip/2]).

            choose({matched,M}) -> [{K,V} || K := V <- M];
            choose(X) -> X.
            build({matched,M}) -> #{K=>{V,K} || K := V <- M};
            build(T) -> {fallback,T}.
            skip(true, M) -> M;
            skip(false, M) -> [V || _ := V <- M].

            probe() ->
                [{k,v}] = choose({matched,#{k=>v}}), other = choose(other),
                #{k:={v,k}} = build({matched,#{k=>v}}), {fallback,bad} = build(bad),
                bad = skip(true,bad), [] = skip(false,#{}),
                {'EXIT',{{bad_generator,invalid},_}} = (catch choose({matched,invalid})),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_map_iterator_branch_frame",
            source,
            "6d3cc07201285f3748044b5bfa27474e86f40511e4a4b28ed15e7b7304a53208"
        );
    }
}
