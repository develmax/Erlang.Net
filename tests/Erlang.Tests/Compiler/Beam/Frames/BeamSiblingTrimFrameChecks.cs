namespace Erlang.Tests;

internal static class BeamSiblingTrimFrameChecks
{
    internal const string TestName = "compiler/beam/compacts-an-owned-frame-beside-a-sibling-partial-trim";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_sibling_trim_frame).
            -export([probe/0, sibling/3, join/3, complete/3]).

            sibling(A,B,left) -> V = id(A), {id(B),V};
            sibling(A,B,right) -> V = id(B), {id(A),V,B}.
            join(A,B,F) ->
                V = case F of left -> id(A); right -> id(B) end,
                {id(V),A,B}.
            complete(A,B,F) ->
                V = id(A),
                case F of left -> id(V); right -> {id(B),V} end.
            id(X) -> X.

            probe() ->
                {b,a} = sibling(a,b,left), {a,b,b} = sibling(a,b,right),
                {a,a,b} = join(a,b,left), {b,a,b} = join(a,b,right),
                a = complete(a,b,left), {b,a} = complete(a,b,right),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_sibling_trim_frame",
            source,
            "aa1c762c1880e1a774fa9787c3e905ee41a64c66d5b7e6c1f0d71319ecad5bc4"
        );
    }
}
