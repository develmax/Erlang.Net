namespace Erlang.Tests;

internal static class BeamDeadTupleProjectionChecks
{
    internal const string TestName = "compiler/beam/removes-projections-without-a-live-successor";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_dead_tuple_projection).
            -export([probe/0, unused/1, retry/1, heap/1]).

            unused({tag,A,_}) -> A;
            unused(_) -> no.
            retry({tag,A,_}) when A =:= ok -> A;
            retry({tag,_,B}) -> {retry,B};
            retry(T) -> {reject,T}.
            heap({tag,A,B}) -> {A,[B,A]};
            heap(X) -> {other,X}.

            probe() ->
                a = unused({tag,a,b}), no = unused({tag,a}),
                ok = retry({tag,ok,b}), {retry,b} = retry({tag,no,b}),
                {reject,no} = retry(no), {a,[b,a]} = heap({tag,a,b}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_dead_tuple_projection",
            source,
            "9b044419c48a6162d06f4bed7b4a7ee20cf91d9c175ccf11f1739936f2720463"
        );
    }
}
