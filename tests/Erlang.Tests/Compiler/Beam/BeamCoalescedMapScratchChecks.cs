namespace Erlang.Tests;

internal static class BeamCoalescedMapScratchChecks
{
    internal const string TestName = "compiler/beam/coalesces-checked-map-scratch-projections";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_coalesced_map_scratch).
            -export([probe/0, lookup/1, again/2, saved/2]).

            lookup(#{first:=A,extra:=B}) -> {A,B};
            lookup(M) -> {missing,M}.
            again(#{first:=A}, #{extra:=B}) -> {A,B};
            again(M, N) -> {M,N}.
            saved(#{first:=A,extra:=B}, P) -> {id(A),B,P};
            saved(M, P) -> {P,M}.
            id(X) -> X.

            probe() ->
                {a,b} = lookup(#{first=>a,extra=>b}), {missing,x} = lookup(x),
                F = #{first=>f}, {missing,F} = lookup(F), {f,e} = again(F,#{extra=>e}),
                {F,F} = again(F,F), {z,F} = saved(F,z), {a,b,z} = saved(#{first=>a,extra=>b},z),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_coalesced_map_scratch",
            source,
            "4b3a22669c41cfe0995d73a66a5969b84a99062fccfd12946f63dae413b55c0f"
        );
    }
}
