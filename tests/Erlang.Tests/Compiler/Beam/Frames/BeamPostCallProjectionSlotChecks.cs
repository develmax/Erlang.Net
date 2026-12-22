namespace Erlang.Tests;

internal static class BeamPostCallProjectionSlotChecks
{
    internal const string TestName = "compiler/beam/promotes-only-post-call-projections-local-to-a-terminal-arm";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_post_call_projection_slot).
            -export([probe/0, project/2, retained/2, joined/2]).

            project(X,P) ->
                V = id(X), case V of {ok,A,B} -> {id(A),B,P}; _ -> P end.
            retained(X,P) ->
                V = id(X), case V of {ok,A,B} -> {id(A),B,P,V}; _ -> {V,P} end.
            joined(X,P) ->
                V = id(X), Y = case V of {ok,A,_} -> id(A); _ -> P end,
                {V,Y,P}.
            id(X) -> X.

            probe() ->
                T = {ok,a,b}, {a,b,p} = project(T,p), p = project(other,p),
                {a,b,p,T} = retained(T,p), {no,p} = retained(no,p),
                {T,a,p} = joined(T,p), {bad,p,p} = joined(bad,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_post_call_projection_slot",
            source,
            "a24d2b7e9c19a9dfa89e07a89008ceea1c53a15d477e9ff711b2aac6af8d3777"
        );
    }
}
