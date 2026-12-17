namespace Erlang.Tests;

internal static class BeamConsumedPreCallRootsChecks
{
    internal const string TestName = "compiler/beam/retains-entry-roots-through-heap-before-the-first-call";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_consumed_pre_call_roots).
            -export([probe/0, entry/3, live/3, different/3]).

            entry(A,B,C) -> L = [B,C], V = id({A,L}), {V,L}.
            live(A,B,C) -> L = [B,C], V = id({A,L}), {V,L,A,B,C}.
            different(A,B,C) -> L = [A,B], V = id(C), {L,V,C}.
            id(X) -> X.

            probe() ->
                {{a,[b,c]},[b,c]} = entry(a,b,c), {{a,[b,c]},[b,c],a,b,c} = live(a,b,c),
                {[a,b],c,c} = different(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_consumed_pre_call_roots",
            source,
            "14ff8249233f1ccad1b63a5000816016b6bcb1e62e1f3e178f37ed83141913bd"
        );
    }
}
