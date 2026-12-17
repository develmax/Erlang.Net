namespace Erlang.Tests;

internal static class BeamEntryLiteralRematerializationChecks
{
    internal const string TestName = "compiler/beam/rematerializes-closed-entry-frame-reads";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_entry_literal_rematerialization).
            -export([probe/0, spill/1, rebound/2, typed/2, inherited/2]).

            spill(X) -> S = {success,[1,2]}, {id(X),S}.
            rebound(X, B) -> S = case B of true -> success; false -> id(X) end, {id(B),S}.
            typed(N,X) when is_integer(N) -> {id(X),N+1};
            typed(N,X) -> {id(N),X}.
            inherited(X, B) ->
                S = id(X),
                case B of true -> {id(S),[literal],S}; false -> {id(B),S} end.
            id(X) -> X.

            probe() ->
                {k,{success,[1,2]}} = spill(k), {true,success} = rebound(x,true),
                {false,x} = rebound(x,false), {n,4} = typed(3,n), {k,s} = typed(k,s),
                {q,[literal],q} = inherited(q,true), {false,q} = inherited(q,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_entry_literal_rematerialization",
            source,
            "251922c2597cae41f564dfef43ace46f2d15da91e370a2a17738de37038a7cd4"
        );
    }
}
