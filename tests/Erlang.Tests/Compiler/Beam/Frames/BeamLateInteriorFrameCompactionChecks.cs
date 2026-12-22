namespace Erlang.Tests;

internal static class BeamLateInteriorFrameCompactionChecks
{
    internal const string TestName = "compiler/beam/revisits-unused-interior-frame-slots";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_late_interior_frame_compaction).
            -export([probe/0, compact/3, first/3, trimmed/3]).

            compact(A,B,C) -> X = id(A), Y = id(B), Z = id({X,Y}), {id(C),Z}.
            first(A,B,C) -> X = id(A), Y = id(B), Z = id({X,Y}), {id(C),Z,X,A}.
            trimmed(A,B,C) -> X = id(A), Y = id(B), case C of true -> id(X); false -> {Y,id(B)} end.
            id(X) -> X.

            probe() ->
                {c,{a,b}} = compact(a,b,c), {c,{a,b},a,a} = first(a,b,c),
                a = trimmed(a,b,true), {b,b} = trimmed(a,b,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_late_interior_frame_compaction",
            source,
            "59a6d2aeeb566f6a27057980e65e9ad7860d8d3725ff9eb56de867c9d1e63f2a"
        );
    }
}
