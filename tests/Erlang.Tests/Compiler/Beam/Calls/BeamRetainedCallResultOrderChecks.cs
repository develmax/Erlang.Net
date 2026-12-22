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
            "069f139f6773ee034d70cb96b676d15588659c272b5ba032d7fb3b83c372f43a"
        );
    }
}
