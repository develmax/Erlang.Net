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
            "ebe710667d578d4c337fb3d9e764e04999cb2f6400796999cd617235363e3655"
        );
    }
}
