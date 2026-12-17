namespace Erlang.Tests;

internal static class BeamFinalLineOrderChecks
{
    internal const string TestName = "compiler/beam/orders-ordinary-lines-by-final-instruction-use";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_final_line_order).
            -export([probe/0, first/1, second/1, choose/2]).

            -file("first_line_order_probe.erl", 600).
            first(X) -> 10 div X.
            -file("second_line_order_probe.erl", 3).
            second(X) -> element(2,X).
            -file("first_line_order_probe.erl", 900).
            choose(true, X) -> first(X);
            choose(false, X) -> second(X).

            probe() ->
                5 = choose(true,2), value = choose(false,{x,value}),
                {'EXIT',{badarith,_}} = (catch first(0)),
                {'EXIT',{badarg,_}} = (catch second(invalid)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_final_line_order",
            source,
            "857a3795e310ef3e0483cf3856eb0cd275c65ef8c85405c39067d9c6c92a3a49"
        );
    }
}
