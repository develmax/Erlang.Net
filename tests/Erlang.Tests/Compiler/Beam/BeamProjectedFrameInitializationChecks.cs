namespace Erlang.Tests;

internal static class BeamProjectedFrameInitializationChecks
{
    internal const string TestName = "compiler/beam/projects-an-entry-list-across-a-repeated-frame-clear";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projected_frame_initialization).
            -export([probe/0, head/2, overwrite/2, guard_head/2]).

            head([H|T], X) -> V = id(X), W = id(V), {W,H,T};
            head(_, X) -> {empty,X}.
            overwrite([H|T], X) -> V = id({H,X}), W = id(T), {W,V,X}.
            guard_head([H|T], X) when X =:= H -> {id(T),H};
            guard_head(S, X) -> {X,S}.
            id(X) -> X.

            probe() ->
                {x,h,[t]} = head([h,t],x), {empty,x} = head([],x),
                {t,{h,x},x} = overwrite([h|t],x), {[b],a} = guard_head([a,b],a),
                {x,[a,b]} = guard_head([a,b],x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projected_frame_initialization",
            source,
            "d49e7644eddab629d99fbdfb25f810bb04b7664df5d618a49267f3e2e9e29537"
        );
    }
}
