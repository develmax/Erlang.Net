namespace Erlang.Tests;

internal static class BeamRetainedListClosureChecks
{
    internal const string TestName = "compiler/beam/shares-uncaptured-closure-heap-with-retained-list";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retained_list_closure).
            -export([probe/0, closed/2, retained/2, capture/2, reused/2]).

            closed(A,B) -> L = [A,B], use(L,fun(X) -> {ok,X} end).
            retained(A,B) -> L = [A,B], {use(L,fun(X) -> {ok,X} end),L}.
            capture(A,B) -> L = [A,B], use(L,fun(X) -> {B,X} end).
            reused(A,B) -> F = fun(X) -> {ok,X} end, {use([A,B],F),F(A)}.
            use(L,F) -> F(L).

            probe() ->
                {ok,[a,b]} = closed(a,b), {{ok,[a,b]},[a,b]} = retained(a,b),
                {b,[a,b]} = capture(a,b), {{ok,[a,b]},{ok,a}} = reused(a,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retained_list_closure",
            source,
            "d9b2b88f1a464827398a759b3f17333de978b9e7347e3f725c7790aa8c0420b0"
        );
    }
}
