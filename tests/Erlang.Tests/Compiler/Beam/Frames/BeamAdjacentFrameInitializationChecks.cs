namespace Erlang.Tests;

internal static class BeamAdjacentFrameInitializationChecks
{
    internal const string TestName = "compiler/beam/merges-adjacent-initializations-of-one-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_adjacent_frame_initialization).
            -export([probe/0, same/3, separated/3, separate/3]).

            same(A,B,C) -> X = id(A), Y = id(B), Z = id(C), {X,Y,Z}.
            separated(A,B,C) -> X = id(A), T = [B,C], Y = id(T), {X,Y,A}.
            separate(A,B,C) ->
                case A of true -> {id(B),C}; false -> {B,id(C),A} end.
            id(X) -> X.

            probe() ->
                {a,b,c} = same(a,b,c), {a,[b,c],a} = separated(a,b,c),
                {b,c} = separate(true,b,c), {b,c,false} = separate(false,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_adjacent_frame_initialization",
            source,
            "dbf276bfd1a874f10c436cd60f2cd610be4d565e41570e1c4478af4a01aec051"
        );
    }
}
