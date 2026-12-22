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
            "173f46b612e702dd65991dfde8fd84cc17665a27ea8a22fd94a8226dfdb6fd90"
        );
    }
}
