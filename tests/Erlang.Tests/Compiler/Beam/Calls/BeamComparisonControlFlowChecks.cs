namespace Erlang.Tests;

internal static class BeamComparisonControlFlowChecks
{
    internal const string TestName = "compiler/beam/branches-directly-on-exhaustive-comparisons";
    private const string WrongImage = "An exhaustive comparison case must compile to the same direct tests as its guard form.";
    private const string Fixture = "beam_compare_control_flow.erl";
    private const string Source = """
        -module(beam_compare_control_flow).
        -export([relation/2, equality/2]).
        relation(A, B) -> case A > B of true -> big; false -> small end.
        equality(A, B) -> case A =:= B of false -> {small,A}; true -> {big,B} end.
        """;

    internal static async Task Run()
    {
        string guards = Source
            .Replace("case A > B of true -> big; false -> small end", "if A > B -> big; true -> small end", StringComparison.Ordinal)
            .Replace(
                "case A =:= B of false -> {small,A}; true -> {big,B} end",
                "if A =:= B -> {big,B}; true -> {small,A} end",
                StringComparison.Ordinal
            );
        byte[] actual = BeamCompilerOracle.CompileAndCompare(Source, Fixture);
        if (!actual.SequenceEqual(BeamCompilerOracle.CompileAndCompare(guards, Fixture)))
        {
            throw new InvalidOperationException(WrongImage);
        }

        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_comparison_control_flow).
            -export([probe/0, computed/2, short/2, fallback/2, inverted/2]).

            computed(A,B) -> case hd(A) =:= B of true -> hit; false -> miss end.
            short(A,B) -> case A =:= B of true -> equal end.
            fallback(A,B) -> case A =:= B of true when B =:= ok -> ok; _ -> no end.
            inverted(A,B) -> case A == B of false -> unequal; true -> equal end.

            probe() ->
                hit = computed([1],1),
                miss = computed([1.0],1),
                {'EXIT',{badarg,_}} = catch computed([],a),
                equal = short(x,x),
                {'EXIT',{{case_clause,false},_}} = catch short(1.0,1),
                ok = fallback(ok,ok),
                no = fallback(x,x),
                no = fallback(x,y),
                equal = inverted(1,1.0),
                unequal = inverted(a,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_comparison_control_flow",
            source,
            "9440108c937b5728253c0b39f9fce57271d157cc315a5a1b78e3ff34e6192828"
        );
    }
}
