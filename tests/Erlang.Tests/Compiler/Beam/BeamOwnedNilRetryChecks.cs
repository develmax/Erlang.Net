namespace Erlang.Tests;

internal static class BeamOwnedNilRetryChecks
{
    internal const string TestName = "compiler/beam/keeps-nonempty-status-retry-in-fallthrough";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_owned_nil_retry).
            -export([probe/0, retry/2, retained/2]).

            retry(S, P) ->
                case id(S) of [] -> S; [H|T] -> id({ok,H,T,P}); _ -> {other,P} end.
            retained(S, P) ->
                case id(S) of [] -> {S,P}; [_|T] -> {id(T),S,P}; _ -> {other,S,P} end.
            id(X) -> X.

            probe() ->
                [] = retry([],p), {ok,a,[b],p} = retry([a,b],p), {other,p} = retry(no,p),
                {[],p} = retained([],p), {[b],[a,b],p} = retained([a,b],p),
                {other,no,p} = retained(no,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_owned_nil_retry",
            source,
            "8d66c7066fa9508045c5f133803462e515cb73e8ce3e53d0fc59998ac21a34d2"
        );
    }
}
