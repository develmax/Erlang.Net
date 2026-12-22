namespace Erlang.Tests;

internal static class BeamCheckedTupleHeapChecks
{
    internal const string TestName = "compiler/beam/hoists-heap-before-checked-tuple-reads-with-proven-roots";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_tuple_heap).
            -export([probe/0, build/2, keep/2, dependent/2]).

            build({A,B},P) when is_atom(P) -> {B,[A,P]};
            build(T,P) -> {miss,T,P}.
            keep({A,B}=T,P) when is_atom(P) -> {B,[A,P],T}.
            dependent({A,B},P) when A =:= P -> {B,[A,P]};
            dependent(T,P) -> {no,T,P}.

            probe() ->
                T = {a,b}, {b,[a,p]} = build(T,p), {miss,T,1} = build(T,1),
                {miss,no,p} = build(no,p), {b,[a,p],T} = keep(T,p),
                {b,[a,a]} = dependent(T,a), {no,T,p} = dependent(T,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_tuple_heap",
            source,
            "54501bb07659d043d5c9de7fafc5e076d56fb6a1b2bada632ad23f9f16ee89a1"
        );
    }
}
