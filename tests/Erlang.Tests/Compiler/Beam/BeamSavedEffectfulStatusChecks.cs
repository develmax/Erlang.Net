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
            "5bc3037ed46c4b360892c87c751dad5dae9bcdfe52d1e515c3065c657badc2c7"
        );
    }
}
