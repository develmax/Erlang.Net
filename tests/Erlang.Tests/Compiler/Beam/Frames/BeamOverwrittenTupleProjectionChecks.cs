namespace Erlang.Tests;

internal static class BeamOverwrittenTupleProjectionChecks
{
    internal const string TestName = "compiler/beam/removes-overwritten-tuple-projections";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_overwritten_tuple_projection).
            -export([probe/0, dead/2, keep/2, fail/2]).

            dead({A,_},X) -> _ = A, id(X).
            keep({A,_},X) -> V = id(X), {A,V}.
            fail(T,X) -> _ = element(2,T), id(X).
            id(X) -> X.

            probe() ->
                x = dead({a,b},x), {a,x} = keep({a,b},x),
                x = fail({a,b},x), {'EXIT',{badarg,_}} = (catch fail({a},x)),
                {'EXIT',{function_clause,_}} = (catch dead(bad,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_overwritten_tuple_projection",
            source,
            "c32acc8d4c690d087698c4123415b124f9b49afbdefa99494a44a6530b4372c3"
        );
    }
}
