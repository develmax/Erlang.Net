namespace Erlang.Tests;

internal static class BeamTransientArgumentFrameChecks
{
    internal const string TestName = "compiler/beam/folds-transient-call-argument-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_transient_argument_frame).
            -export([probe/0, move/3, cycle/3, heap/3, unused/3]).

            move(A,B,C) -> V = id(A), finish(V,B,C).
            cycle(A,B,C) -> V = id(A), finish(B,C,V).
            heap(A,B,C) -> V = id(A), finish([V,B],C,V).
            unused(A,B,C) -> _ = touch(A), finish(C,B,C).
            touch(X) -> put(value,X).
            finish(A,B,C) -> {A,B,C}.
            id(X) -> X.

            probe() ->
                {a,b,c} = move(a,b,c), {b,c,a} = cycle(a,b,c),
                {[a,b],c,a} = heap(a,b,c), {c,b,c} = unused(a,b,c), a = erase(value),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_transient_argument_frame",
            source,
            "c7f989337e1aa349ecd395034cc4660dd6f162f69e97929baa00d063535a8ada"
        );
    }
}
