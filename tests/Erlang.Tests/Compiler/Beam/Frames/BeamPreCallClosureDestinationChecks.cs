namespace Erlang.Tests;

internal static class BeamPreCallClosureDestinationChecks
{
    internal static async Task Run()
    {
        const string source = """
            -module(beam_pre_call_closure_destination).
            -export([probe/0, before/2, captured/2, outgoing/2, interior/3]).

            before(A,B) -> use(A,fun(X) -> {tag,X} end,B).
            captured(A,B) -> use(A,fun(X) -> {A,X} end,B).
            outgoing(A,B) -> use(B,fun(X) -> {X,B} end,A).
            interior(A,B,C) ->
                F = case C of true -> fun(X) -> {A,X} end; false -> fun(X) -> {B,X} end end,
                use(A,F,B).
            use(V,F,W) -> {V,F(W)}.

            probe() ->
                {a,{tag,b}} = before(a,b), {a,{a,b}} = captured(a,b), {b,{a,b}} = outgoing(a,b),
                {a,{a,b}} = interior(a,b,true), {a,{b,b}} = interior(a,b,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_pre_call_closure_destination",
            source,
            "e3bcce07bd09d47dab9bfdf5e783f6459dc55da5ba5cdd2ef5bc260169897b5e"
        );
    }
}
