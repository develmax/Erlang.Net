namespace Erlang.Tests;

internal static class BeamRepeatedConstructionClearChecks
{
    internal const string TestName = "compiler/beam/removes-a-construction-clear-only-for-initialized-slots";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_repeated_construction_clear).
            -export([probe/0, build/3, replace/3, retained/3]).

            build(A,B,C) -> H = id(A), T = [H|B], {id(T),C}.
            replace(A,B,C) -> H = id(A), T = [H|B], Q = id(C), [T,Q].
            retained(A,B,C) -> H = id(A), T = [H|B], {id(T),H,A,B,C}.
            id(X) -> X.

            probe() ->
                {[a|b],c} = build(a,b,c), [[a|b],c] = replace(a,b,c),
                {[a|b],a,a,b,c} = retained(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_repeated_construction_clear",
            source,
            "9a1ebd4799a6cf267fe98183b02857095c6537748193fc9e84775743196898c5"
        );
    }
}
