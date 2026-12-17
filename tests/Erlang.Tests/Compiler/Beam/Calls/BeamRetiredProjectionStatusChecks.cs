namespace Erlang.Tests;

internal static class BeamRetiredProjectionStatusChecks
{
    internal const string TestName = "compiler/beam/reuses-the-last-projected-root-for-terminal-cleanup";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retired_projection_status).
            -export([probe/0, cleanup/2, retain/2, alias/1]).

            cleanup({status,S},R) -> release(R), S;
            cleanup(T,R) -> release(R), {bad,T}.
            retain({status,S}=T,R) -> release(R), {S,T,R}.
            alias({status,S}=T) -> release(T), S.
            release(R) -> put(resource,R).

            probe() ->
                T = {status,done}, done = cleanup(T,r), r = erase(resource),
                {bad,other} = cleanup(other,failed), failed = erase(resource),
                {done,T,s} = retain(T,s), s = erase(resource), done = alias(T), T = erase(resource),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retired_projection_status",
            source,
            "3cb89934b042d509f5d8b82e041422e92b74eb5efe8f1de28766ea98467c6c80"
        );
    }
}
