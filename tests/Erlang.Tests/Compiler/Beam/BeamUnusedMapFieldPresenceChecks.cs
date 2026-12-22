namespace Erlang.Tests;

internal static class BeamUnusedMapFieldPresenceChecks
{
    internal const string TestName = "compiler/beam/uses-map-presence-for-unused-checked-key";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_unused_map_field_presence).
            -export([probe/0, required/1, saved/2, exact/1]).

            required(#{required:=_,retained:=V}) -> V;
            required(_) -> missing.
            saved(#{required:=K,retained:=V},S) -> {id(K),V,S};
            saved(M,S) -> {M,S}.
            exact(#{1:=_,1.0:=V}) -> {ok,V};
            exact(_) -> no.
            id(V) -> V.

            probe() ->
                M = #{required=>a,retained=>b}, b = required(M), missing = required(#{retained=>b}),
                missing = required(invalid), {a,b,k} = saved(M,k), {#{},k} = saved(#{},k),
                {ok,y} = exact(#{1=>x,1.0=>y}), no = exact(#{1=>x}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_unused_map_field_presence",
            source,
            "2227fccf9ed3bca43569221c0bb14f1f4bcb34727d45a8daeda64c8e46148ba1"
        );
    }
}
