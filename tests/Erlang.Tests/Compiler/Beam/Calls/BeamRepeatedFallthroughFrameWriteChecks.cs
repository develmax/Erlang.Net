namespace Erlang.Tests;

internal static class BeamRepeatedFallthroughFrameWriteChecks
{
    internal const string TestName = "compiler/beam/keeps-one-copy-at-a-repeated-fallthrough-frame-write";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_repeated_fallthrough_frame_write).
            -export([probe/0, same/2, different/2, heap/2]).

            same(X,B) -> Y = case B of true -> id(X), X; false -> X end, {id(Y),X}.
            different(X,B) -> Y = case B of true -> id(other); false -> X end, {id(Y),X}.
            heap(X,B) -> Y = case B of true -> [X]; false -> X end, {id(Y),X}.
            id(X) -> X.

            probe() ->
                {x,x} = same(x,true), {x,x} = same(x,false), {other,x} = different(x,true),
                {x,x} = different(x,false), {[x],x} = heap(x,true), {x,x} = heap(x,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_repeated_fallthrough_frame_write",
            source,
            "76d7b917a57f2522e1d76dcc703611c046993f430b46398f9c84d5cf042ec332"
        );
    }
}
