namespace Erlang.Tests;

internal static class BeamOwnedDeadTrimSlotsChecks
{
    internal const string TestName = "compiler/beam/compacts-dead-slots-across-an-owned-trim";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_owned_dead_trim_slots).
            -export([probe/0, trim/3, conflict/3, heap/3]).

            trim(A,B,C) -> K = id(A), V = id({B,K}), {id(V),C}.
            conflict(A,B,C) -> K = id(A), V = case C of true -> id({B,K}); false -> A end, {V,B,K}.
            heap(A,B,C) -> K = id(A), V = id([B,K]), {id(V),[C,K]}.
            id(X) -> X.

            probe() ->
                {{b,a},c} = trim(a,b,c), {{b,a},b,a} = conflict(a,b,true), {a,b,a} = conflict(a,b,false),
                {[b,a],[c,a]} = heap(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_owned_dead_trim_slots",
            source,
            "cbe1c6b1f4c965cbaffcd829b93472915f31ccc19a4d4de87ff32fcb1358ab6f"
        );
    }
}
