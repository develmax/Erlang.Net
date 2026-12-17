namespace Erlang.Tests;

internal static class BeamAlternativeTupleArmFrameChecks
{
    internal const string TestName = "compiler/beam/checks-tag-before-allocating-alternative-tuple-arm";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_alternative_tuple_arm_frame).
            -export([probe/0, choose/2, keep/2]).

            choose(first, B) -> B;
            choose({tag,A}, B) when is_integer(A) -> {id(A),B}.
            keep({tag,A}=T, B) -> {id(A),T,B};
            keep(T, B) -> {T,id(B)}.
            id(X) -> X.

            probe() ->
                p = choose(first,p), {4,p} = choose({tag,4},p),
                {'EXIT',{function_clause,_}} = (catch choose({bad,4},p)),
                {'EXIT',{function_clause,_}} = (catch choose({tag,no},p)),
                {a,{tag,a},p} = keep({tag,a},p), {{other,2},q} = keep({other,2},q),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_alternative_tuple_arm_frame",
            source,
            "be1d6e31d4db0c0f43b82354bbd1bfdb22e52c5042927cb986ce1c41f0ebe0ea"
        );
    }
}
