namespace Erlang.Tests;

internal static class BeamClearedCallProjectionCopyChecks
{
    internal const string TestName = "compiler/beam/removes-cleared-call-projection-copy-pairs";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_cleared_call_projection_copy).
            -export([probe/0, project/2, double/2, kept/2]).

            project({tag,A}, X) -> V = id(X), send_pair(V,A).
            double({tag,A}, X) -> V = id(X), send_pair(A,{A,V}).
            kept({tag,A}=T, X) -> V = id(X), {send_pair(V,A),T}.
            send_pair(A,B) -> {A,B}.
            id(V) -> V.

            probe() ->
                {x,a} = project({tag,a},x), {a,{a,x}} = double({tag,a},x),
                {{x,a},{tag,a}} = kept({tag,a},x),
                {'EXIT',{function_clause,_}} = (catch project(no,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_cleared_call_projection_copy",
            source,
            "67944e602235828299d602fe59fc9b0b501c4c4cd671edf9ddc76e2a2db7ab9b"
        );
    }
}
