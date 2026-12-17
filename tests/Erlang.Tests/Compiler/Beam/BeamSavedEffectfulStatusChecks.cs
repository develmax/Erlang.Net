namespace Erlang.Tests;

internal static class BeamSavedEffectfulStatusChecks
{
    internal const string TestName = "compiler/beam/partitions-saved-effectful-status-cases";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_saved_effectful_status).
            -export([probe/0, saved/2, replace/2]).

            saved(S, P) ->
                A = id(S),
                put(state,{A,P}),
                case A of ok -> P; {error,R} -> {R,A,P} end.
            replace(S, P) ->
                A = id(S),
                B = put(state,P),
                {A,B,get(state)}.
            id(X) -> X.

            probe() ->
                p = saved(ok,p), {ok,p} = get(state),
                {e,{error,e},q} = saved({error,e},q), {{error,e},q} = get(state),
                {'EXIT',{{case_clause,bad},_}} = (catch saved(bad,r)),
                {ok,{bad,r},x} = replace(ok,x), x = erase(state),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_saved_effectful_status",
            source,
            "cca4e3f35b36ec79ead6ba3b52a1ab6088148898bcb12e052c19f5ce4ce1d76b"
        );
    }
}
