namespace Erlang.Tests;

internal static class BeamClosureResultCheckedArgumentChecks
{
    internal const string TestName = "compiler/beam/forwards-a-closure-call-result-to-checked-arguments";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_closure_result_checked_argument).
            -export([probe/0, call/2, other/2, retain/2]).

            call(F,X) ->
                case F(X) of {ok,V} -> submit(V,X); {error,E} -> submit(X,E) end.
            other(F,X) -> {ok,V,W} = F(X), submit(W,V).
            retain(F,X) -> {ok,V}=R = F(X), {submit(V,X),R}.
            submit(A,B) -> {A,B}.

            probe() ->
                F = fun(V) -> {ok,{value,V}} end, {{value,x},x} = call(F,x),
                {x,e} = call(fun(_) -> {error,e} end,x),
                {second,first} = other(fun(_) -> {ok,first,second} end,x),
                {{{value,y},y},{ok,{value,y}}} = retain(F,y),
                {'EXIT',{{case_clause,wrong},_}} = (catch call(fun(_) -> wrong end,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closure_result_checked_argument",
            source,
            "0c6dad05fd9098c19c2a027a142107ec4186d403e1bb1232660f1ecb5b2cfb90"
        );
    }
}
