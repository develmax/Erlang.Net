namespace Erlang.Tests;

internal static class BeamProjectionInitializationChecks
{
    internal const string TestName = "compiler/beam/skips-a-projection-slot-initialized-before-the-first-root-scan";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projection_initialization).
            -export([probe/0, project/2, first_scan/2, sibling/2]).

            project({A,B}, X) -> {id(X),A,B}.
            first_scan(T, X) -> V = id(X), {element(2,T),V,T}.
            sibling(T, X) -> case T of {A,B} -> {id(A),B,X}; _ -> {id(X),T} end.
            id(X) -> X.

            probe() ->
                {x,a,b} = project({a,b},x), {b,x,{a,b}} = first_scan({a,b},x),
                {'EXIT',{badarg,_}} = (catch first_scan(bad,x)),
                {a,b,x} = sibling({a,b},x), {x,other} = sibling(other,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projection_initialization",
            source,
            "4209358257b8dc52beae5133a9d9c5c7e91d0bb996c79ea78c9358c6946f0e71"
        );
    }
}
