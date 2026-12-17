namespace Erlang.Tests;

internal static class BeamColdBooleanCaseLineChecks
{
    internal const string TestName = "compiler/beam/moves-a-cold-boolean-exit-only-with-an-equivalent-line";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_cold_boolean_case_line).
            -export([probe/0, wait/1, separate/2]).

            wait(X) ->
                case value(X) of
                    true -> ok;
                    false -> waiting
                end.
            separate(X, Y) ->
                case value(X) of
                    true -> case Y of true -> ok; false -> later end;
                    false -> waiting
                end.
            value(V) -> V.

            probe() ->
                ok = wait(true), waiting = wait(false), later = separate(true,false),
                waiting = separate(false,other),
                {'EXIT',{{case_clause,a},_}} = (catch wait(a)),
                {'EXIT',{{case_clause,b},_}} = (catch separate(true,b)),
                {'EXIT',{{case_clause,c},_}} = (catch separate(c,true)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_cold_boolean_case_line",
            source,
            "3502ed2a93f5c528737db5b25f3dd6fd352b40c5b3f6e930840ac4b55dc6fdf2"
        );
    }
}
