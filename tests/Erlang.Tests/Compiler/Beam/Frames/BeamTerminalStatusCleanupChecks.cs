namespace Erlang.Tests;

internal static class BeamTerminalStatusCleanupChecks
{
    internal const string TestName = "compiler/beam/trims-a-terminal-cleanup-to-its-returned-status";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_status_cleanup).
            -export([probe/0, cleanup/2, alias/1, checked/2, alternate/2]).

            cleanup(S,R) -> V = id(S), release(R), V.
            alias(S) -> V = id(S), release(V), V.
            checked({ok,S},R) -> V = id(S), release(R), V;
            checked(T,_) -> {error,T}.
            alternate(S,R) -> V = id(S), release({other,R}), {V,R}.
            id(V) -> V.
            release(R) -> put(last,R).

            probe() ->
                done = cleanup(done,r), r = erase(last), same = alias(same), same = erase(last),
                s = checked({ok,s},x), x = erase(last), {error,bad} = checked(bad,y),
                undefined = get(last), {a,b} = alternate(a,b), {other,b} = erase(last),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_status_cleanup",
            source,
            "3a0e052927c02b8110dc1355711afc3a041d43e7e41972045a882401544a5cac"
        );
    }
}
