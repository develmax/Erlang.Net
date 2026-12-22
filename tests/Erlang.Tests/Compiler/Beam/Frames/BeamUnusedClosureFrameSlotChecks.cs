namespace Erlang.Tests;

internal static class BeamUnusedClosureFrameSlotChecks
{
    internal const string TestName = "compiler/beam/compacts-unused-slots-in-owned-closure-frames";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_unused_closure_frame_slot).
            -export([probe/0, closed/2, captured/2, read/2]).

            closed(A,B) -> V = id(A), F = fun(X) -> {fixed,X} end, {F(B),V}.
            captured(A,B) -> V = id(A), F = fun(X) -> {V,X} end, F(B).
            read(A,B) -> V = id(A), F = fun(X) -> {A,X} end, {F(B),V,A}.
            id(X) -> {r,X}.

            probe() ->
                {{fixed,b},{r,a}} = closed(a,b), {{r,a},b} = captured(a,b),
                {{a,b},{r,a},a} = read(a,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_unused_closure_frame_slot",
            source,
            "baa7f1d7804d85e6101f304628c18e3203857d96f72f243fdee58328302d51e9"
        );
    }
}
