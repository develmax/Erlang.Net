namespace Erlang.Tests;

internal static class BeamDisjointFrameReuseChecks
{
    internal static async Task Run()
    {
        const string source = """
            -module(beam_disjoint_frame_reuse).
            -export([probe/0, reuse/2, overlapping/2, disjoint/3]).

            reuse(A, B) -> C = id(A), D = id(C), {id(B),D}.
            overlapping(A, B) -> C = id(A), D = id(C), {id(B),A,D}.
            disjoint(A, B, true) -> {id(A),B};
            disjoint(A, B, false) -> {id(B),A}.
            id(X) -> X.

            probe() ->
                {b,a} = reuse(a,b), {b,a,a} = overlapping(a,b),
                {a,b} = disjoint(a,b,true), {b,a} = disjoint(a,b,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_disjoint_frame_reuse",
            source,
            "add3364caee1fa55000a4a38aacaed776fe287d5961343fb69d5b207c011a5fa"
        );
    }
}
