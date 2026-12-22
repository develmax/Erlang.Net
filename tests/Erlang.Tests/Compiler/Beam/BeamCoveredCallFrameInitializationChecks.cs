namespace Erlang.Tests;

internal static class BeamCoveredCallFrameInitializationChecks
{
    internal const string TestName = "compiler/beam/elides-a-covered-frame-clear-between-ordinary-calls";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_covered_call_frame_initialization).
            -export([probe/0, covered/2, uncovered/2, join/3]).

            covered(A, B) -> V = id(A), W = id(B), {V,W}.
            uncovered(A, B) -> V = id(A), W = id(B), {A,V,W}.
            join(A, B, Mode) ->
                V = id(A),
                case Mode of yes -> {V,id(B)}; no -> {V,A,B} end.
            id(X) -> X.

            probe() ->
                {a,b} = covered(a,b), {a,a,b} = uncovered(a,b),
                {x,y} = join(x,y,yes), {x,x,y} = join(x,y,no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_covered_call_frame_initialization",
            source,
            "c3006aeec1be90c5cf911e5dd32d65095e5c766de6af4aa7e7d7282f0a7c6a72"
        );
    }
}
