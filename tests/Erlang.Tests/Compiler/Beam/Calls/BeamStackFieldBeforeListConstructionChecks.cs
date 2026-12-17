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
            "2328621e4a314d547b2b9aba64f9f648d9e5011f90796560ba2bead0d9c9b603"
        );
    }
}
