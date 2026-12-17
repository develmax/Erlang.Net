namespace Erlang.Tests;

internal static class BeamSiblingListProjectionsChecks
{
    internal const string TestName = "compiler/beam/schedules-checked-tuple-list-projections";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_sibling_list_projections).
            -export([probe/0, siblings/2, alias/1, separate/2]).

            siblings({tag,A,B},[H|T]) -> {B,H,A,T};
            siblings(T,L) -> {bad,T,L}.
            alias({tag,A,[H|T]}) -> {H,A,T};
            alias(X) -> {other,X}.
            separate({tag,A,B},L) -> case L of [H|_] -> {H,B}; [] -> {nil,A} end;
            separate(_,L) -> {miss,L}.

            probe() ->
                {b,h,a,t} = siblings({tag,a,b},[h|t]), {bad,x,[]} = siblings(x,[]),
                {h,a,t} = alias({tag,a,[h|t]}), {other,{tag,a,[]}} = alias({tag,a,[]}),
                {h,b} = separate({tag,a,b},[h]), {nil,a} = separate({tag,a,b},[]),
                {miss,x} = separate(no,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_sibling_list_projections",
            source,
            "04a61d8e248807769749f4b8702a25b3c64f657dd295df80e764b8017a0242e0"
        );
    }
}
