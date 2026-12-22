namespace Erlang.Tests;

internal static class BeamColdProtectedProjectionFailureChecks
{
    internal const string TestName = "compiler/beam/outlines-owned-projection-badmatches-in-otp-order";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_cold_protected_projection_failure).
            -export([probe/0, project/2, retained/2]).

            project(A,B) ->
                try {ok,V} = id(A), {ok,W} = id(B), {V,W}
                catch error:{badmatch,X} -> {failed,X}
                end.
            retained(A,B) ->
                try {ok,V} = id(A), {ok,W} = id(B), {V,W,A}
                catch error:{badmatch,X} -> {failed,X,A}
                end.
            id(X) -> X.

            probe() ->
                {a,b} = project({ok,a},{ok,b}), {failed,first} = project(first,second),
                {failed,second} = project({ok,a},second),
                {failed,second,{ok,a}} = retained({ok,a},second), {a,b,{ok,a}} = retained({ok,a},{ok,b}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_cold_protected_projection_failure",
            source,
            "ab0a0f9c1902e5b0958f0e7130a76663e4c1773b1a988aaf5623e2580fa14ead"
        );
    }
}
