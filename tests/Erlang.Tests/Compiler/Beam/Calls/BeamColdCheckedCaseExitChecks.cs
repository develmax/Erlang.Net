namespace Erlang.Tests;

internal static class BeamColdCheckedCaseExitChecks
{
    internal const string TestName = "compiler/beam/places-an-annotated-checked-failure-after-the-return";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_cold_checked_case_exit).
            -export([probe/0, run/1, bare/1, continuation/2]).

            run(X) ->
                {ok,V} = id(X),
                finish(V).
            bare({ok,V}) -> V.
            continuation(X, B) ->
                A = case B of true -> {ok,V} = id(X), V; false -> X end,
                finish(A).
            id(X) -> X.
            finish(V) -> {done,V}.

            probe() ->
                {done,v} = run({ok,v}), {'EXIT',{{badmatch,bad},_}} = (catch run(bad)),
                {'EXIT',{function_clause,_}} = (catch bare(bad)),
                {done,a} = continuation(a,false), {done,b} = continuation({ok,b},true),
                {'EXIT',{{badmatch,no},_}} = (catch continuation(no,true)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_cold_checked_case_exit",
            source,
            "105cf9f4bf7bebd54447bbf52698c879b18fdf8bf307498d360db552d12e7ee5"
        );
    }
}
