namespace Erlang.Tests;

internal static class BeamClosedCatchResultDispatchChecks
{
    internal const string TestName = "compiler/beam/orders-disjoint-caught-tuple-and-atom-results";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_closed_catch_result_dispatch).
            -export([probe/0, dispatch/1, shared/2]).

            dispatch(X) ->
                case catch produce(X) of
                    {ok,A} -> {value,A}; error -> failed; Other -> {other,Other}
                end.
            shared(X, P) ->
                V = case catch produce(X) of {ok,A} -> A; error -> P; Other -> {bad,Other} end,
                {id(V),P}.
            produce({raise,X}) -> throw(X);
            produce(X) -> X.
            id(X) -> X.

            probe() ->
                {value,a} = dispatch({ok,a}), failed = dispatch({raise,error}),
                {other,v} = dispatch(v), {a,p} = shared({ok,a},p), {p,p} = shared(error,p),
                {{bad,b},p} = shared({raise,b},p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closed_catch_result_dispatch",
            source,
            "a9179b055cab4b2466ba179bfcabc8f3f2911a8c94f70cfbc2f85cd1b7c0949e"
        );
    }
}
