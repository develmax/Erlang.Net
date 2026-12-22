namespace Erlang.Tests;

internal static class BeamStackFieldBeforeListConstructionChecks
{
    internal const string TestName = "compiler/beam/schedules-an-independent-stack-field-before-a-list-head";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_stack_field_before_list_construction).
            -export([probe/0, head/2, dependent/2, retained/2]).

            head({A,B}, L) -> V = id(L), [H|T] = V, [{B,H,A}|T].
            dependent({A,B}, L) -> V = id(L), [H|T] = V, [{B,H,T,A}|T].
            retained({A,B}=R,L) -> V = id(L), [H|T] = V, {[{B,H,A}|T],R,L}.
            id(X) -> X.

            probe() ->
                [{b,h,a},t] = head({a,b},[h,t]),
                [{b,h,t,a}|t] = dependent({a,b},[h|t]),
                {[{b,h,a}],{a,b},[h]} = retained({a,b},[h]),
                {'EXIT',{{badmatch,[]},_}} = (catch head({a,b},[])),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_stack_field_before_list_construction",
            source,
            "e2a73cb88cf539c13e39d1133d6b80964694c5cc337b34d3feedec51734e9378"
        );
    }
}
