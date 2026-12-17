namespace Erlang.Tests;

internal static class BeamOutgoingClosureRegisterChecks
{
    internal const string TestName = "compiler/beam/forwards-closure-to-outgoing-register";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_outgoing_closure_register).
            -export([probe/0, outgoing/2, closed/1, keep/2, unknown/2]).

            outgoing(A,B) -> call(fun(X) -> {A,X} end,B).
            closed(V) -> call(fun(X) -> {closed,X} end,V).
            keep(A,B) -> F = fun(V) -> {V,A} end, {call(F,B),F}.
            unknown(F,X) -> call(F,X).
            call(F,V) -> F(V).

            probe() ->
                {a,b} = outgoing(a,b), {closed,x} = closed(x), {{b,a},F} = keep(a,b),
                {c,a} = F(c), {q,a} = unknown(F,q),
                {'EXIT',{{badfun,invalid},_}} = (catch unknown(invalid,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_outgoing_closure_register",
            source,
            "53f7865a748ac4c2dce2ba694bc0a3de53a7055abf1d76987c65b7e18ad9ddd5"
        );
    }
}
