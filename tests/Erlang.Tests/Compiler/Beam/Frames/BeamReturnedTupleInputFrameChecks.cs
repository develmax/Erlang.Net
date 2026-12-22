namespace Erlang.Tests;

internal static class BeamReturnedTupleInputFrameChecks
{
    internal const string TestName = "compiler/beam/roots-returned-tuple-input-without-a-stack-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_returned_tuple_input_frame).
            -export([probe/0, build/2, live/2, interior/3]).

            build(X,P) -> V = id(X), {result,V,P}.
            live(X,P) -> V = id(X), {{result,V,P},X,V}.
            interior(X,P,B) ->
                V = case B of true -> id(X); false -> id(P) end,
                {result,V,P}.
            id(X) -> {tag,X}.

            probe() ->
                {result,{tag,x},p} = build(x,p), {{result,{tag,x},p},x,{tag,x}} = live(x,p),
                {result,{tag,x},p} = interior(x,p,true), {result,{tag,p},p} = interior(x,p,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_returned_tuple_input_frame",
            source,
            "12040e8ac95f7b2a32db1b332fc43a5b8e4dbdc60701a80bfff4c36aa878b369"
        );
    }
}
