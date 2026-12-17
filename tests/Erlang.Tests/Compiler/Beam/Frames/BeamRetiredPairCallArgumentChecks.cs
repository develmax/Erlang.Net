namespace Erlang.Tests;

internal static class BeamRetiredPairCallArgumentChecks
{
    internal const string TestName = "compiler/beam/reuses-a-retired-pair-call-argument-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retired_pair_call_argument).
            -export([probe/0, pair/2, keep/2, touched/2]).

            pair(A,B) -> T = join(A,B), {id(T),B}.
            keep(A,B) -> T = join(A,B), {id(T),B,A,T}.
            touched(A,B) -> T = join(A,B), V = id(B), {id(T),V,T}.
            join(A,B) -> {A,B}.
            id(X) -> {r,X}.

            probe() ->
                T = {a,b}, {{r,T},b} = pair(a,b), {{r,T},b,a,T} = keep(a,b),
                {{r,T},{r,b},T} = touched(a,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retired_pair_call_argument",
            source,
            "89756425ef72b88885c361dcf579fd3e1018336a35cf182fd410bc76824e2397"
        );
    }
}
