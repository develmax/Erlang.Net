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
            "09394a88e8e958261c2d8c4ba75e3722a9748246422103c306194c4af7b0bef9"
        );
    }
}
