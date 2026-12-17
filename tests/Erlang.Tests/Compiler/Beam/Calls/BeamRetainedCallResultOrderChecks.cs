namespace Erlang.Tests;

internal static class BeamRetainedCallResultOrderChecks
{
    internal const string TestName = "compiler/beam/orders-independent-arguments-around-a-retained-call-result";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retained_call_result_order).
            -export([probe/0, order/3, keep/3, reverse/3]).

            order(A,B,C) -> V = produce(A), {consume(B,V,C),V}.
            keep(A,B,C) -> V = produce(A), {consume(B,V,C),V,B,A}.
            reverse(A,B,C) -> V = produce(A), {consume(C,B,V),V,B}.
            produce(A) -> {result,A}.
            consume(A,B,C) -> {A,B,C}.

            probe() ->
                R = {result,a}, {{b,R,c},R} = order(a,b,c),
                {{b,R,c},R,b,a} = keep(a,b,c), {{c,b,R},R,b} = reverse(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retained_call_result_order",
            source,
            "7f4a54d8aa20e0b23f55567838aec6a1108e4b7695babcd9b911655953155c41"
        );
    }
}
