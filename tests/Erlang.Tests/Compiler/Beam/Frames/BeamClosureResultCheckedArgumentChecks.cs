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
            "9812632b8b6018e47239b074d4fe2c4e126adb28d045c2c46767d8613f792ecc"
        );
    }
}
