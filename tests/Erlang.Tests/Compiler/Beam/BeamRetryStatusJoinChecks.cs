namespace Erlang.Tests;

internal static class BeamRetryStatusJoinChecks
{
    internal const string TestName = "compiler/beam/keeps-joined-retry-status-in-its-return-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retry_status_join).
            -export([probe/0, join/2, effect/2]).

            join(Result, Msg) ->
                Status = case id(Result) of ok -> ok; {error,Reason} -> {error,Reason} end,
                effect(Status,Msg), Status.
            effect({error,R},M) -> put(event,{M,R});
            effect(ok,M) -> put(event,M).
            id(X) -> X.

            probe() ->
                ok = join(ok,one), one = get(event),
                {error,e} = join({error,e},two), {two,e} = get(event),
                {'EXIT',{{case_clause,broken},_}} = (catch join(broken,three)),
                {two,e} = erase(event),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retry_status_join",
            source,
            "7caa4042b47c03f2e5d0f9906cafec3ba492597f43caec08f62b757d77e84e23"
        );
    }
}
