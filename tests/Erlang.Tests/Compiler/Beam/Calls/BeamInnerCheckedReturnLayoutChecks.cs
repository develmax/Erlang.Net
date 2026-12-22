namespace Erlang.Tests;

internal static class BeamInnerCheckedReturnLayoutChecks
{
    internal const string TestName = "compiler/beam/orders-an-inner-checked-return-before-outer-exits";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_inner_checked_return_layout).
            -export([probe/0, inner/1, shared/2]).

            inner({ok,X}) ->
                case id(X) of {value,V} -> V; other -> error(inner_error) end;
            inner({error,R}) -> error(R);
            inner(_) -> no.
            shared(X, P) ->
                V = case X of {ok,{value,R}} -> R; {ok,_} -> P; _ -> P end,
                id({V,P}).
            id(V) -> V.

            probe() ->
                v = inner({ok,{value,v}}), no = inner(no),
                {'EXIT',{inner_error,_}} = (catch inner({ok,other})),
                {'EXIT',{outer_error,_}} = (catch inner({error,outer_error})),
                {'EXIT',{{case_clause,bad},_}} = (catch inner({ok,bad})),
                {v,p} = shared({ok,{value,v}},p), {p,p} = shared({ok,bad},p), {p,p} = shared(no,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_inner_checked_return_layout",
            source,
            "b0af7ad7687be57152ae31c17aea6ccfc2ec96b92196561351cb80f3c26a38f4"
        );
    }
}
