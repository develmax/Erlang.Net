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
            "71b901f1691ef4f0141c68df64c9c1d0aaa3a4de6fb5d1e52c4b89d52da98cc9"
        );
    }
}
