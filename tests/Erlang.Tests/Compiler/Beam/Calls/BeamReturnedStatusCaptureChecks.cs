namespace Erlang.Tests;

internal static class BeamReturnedStatusCaptureChecks
{
    internal const string TestName = "compiler/beam/captures-a-cold-call-status-before-the-predicate";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_returned_status_capture).
            -export([probe/0, status/2, retain/2, cleanup/2]).

            status(X,P) ->
                S = id(X),
                case S of ok -> P; _ -> report(S,P) end.
            retain(X,P) ->
                S = id(X),
                case S of ok -> {S,P}; _ -> {P,report(S,P),S} end.
            cleanup(X,P) ->
                S = id(X), report(S,P), case S of ok -> P; _ -> {error,S} end.
            report(S,P) -> put(last,{S,P}), S.
            id(X) -> X.

            probe() ->
                p = status(ok,p), undefined = get(last), failed = status(failed,q),
                {failed,q} = erase(last), {ok,x} = retain(ok,x), {p,e,e} = retain(e,p),
                {e,p} = erase(last), {error,bad} = cleanup(bad,x), {bad,x} = erase(last),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_returned_status_capture",
            source,
            "c6803f0354779371b1fcb05d00e34ef78c19beeb26013eb856497ed5e597e3df"
        );
    }
}
