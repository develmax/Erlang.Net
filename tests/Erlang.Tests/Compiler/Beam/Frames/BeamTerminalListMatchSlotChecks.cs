namespace Erlang.Tests;

internal static class BeamTerminalListMatchSlotChecks
{
    internal const string TestName = "compiler/beam/compacts-the-frame-after-a-terminal-list-match-relay";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_list_match_slot).
            -export([probe/0, relay/2, saved/2, entry/2]).

            relay(X,P) ->
                V = id(X),
                [H|T] = V,
                {H,id(T),P}.
            saved(X,P) ->
                V = id(X), [H|T] = V, {H,id(T),V,X,P}.
            entry([H|T],P) -> {id(H),T,P};
            entry(X,P) -> {no,X,P}.
            id(V) -> V.

            probe() ->
                {h,t,p} = relay([h|t],p), {h,t,[h|t],[h|t],p} = saved([h|t],p),
                {'EXIT',{{badmatch,[]},_}} = (catch relay([],p)), {no,[],p} = entry([],p),
                {no,bad,p} = entry(bad,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_list_match_slot",
            source,
            "96ed491ed9ae252b2e54e5a74b7eb53cea5a5f9ac067c58795823439943a88df"
        );
    }
}
