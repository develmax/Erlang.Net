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
            "8a8d5d3e1b8473ea69003b6186be445758527df44e90214259e055a0dfba0718"
        );
    }
}
