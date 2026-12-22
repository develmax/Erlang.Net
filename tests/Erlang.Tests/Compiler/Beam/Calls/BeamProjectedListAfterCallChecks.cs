namespace Erlang.Tests;

internal static class BeamProjectedListAfterCallChecks
{
    internal const string TestName = "compiler/beam/schedules-an-independent-list-projection-before-saving-a-call-result";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projected_list_after_call).
            -export([probe/0, project/2, keep/2, changed/2]).

            project(L,X) ->
                V = id(X),
                case L of [H|T] -> {H,id(T),V}; [] -> empty end.
            keep(L,X) ->
                V = id(X),
                case L of [H|T] -> {H,V,T}; [] -> {X,V,L} end.
            changed(L,X) -> V = id(L), [H|T] = V, {X,T,H,V}.
            id(X) -> X.

            probe() ->
                {h,t,x} = project([h|t],x), empty = project([],x),
                {x,x,[]} = keep([],x), {h,x,t} = keep([h|t],x),
                {x,t,h,[h|t]} = changed([h|t],x),
                {'EXIT',{{badmatch,[]},_}} = (catch changed([],x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projected_list_after_call",
            source,
            "4d6014fad1ae505e55a3701318fe53efde43cd67671227a91e5940745fcba9b0"
        );
    }
}
