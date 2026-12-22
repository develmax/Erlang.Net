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
            "87ce426bd2d15e7a9e1b384797a31751ccbb8a456b8c93b62e1a00e851a87d9b"
        );
    }
}
