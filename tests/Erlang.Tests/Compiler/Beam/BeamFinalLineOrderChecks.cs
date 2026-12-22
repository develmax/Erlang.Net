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
            "0d2b2a50922ab74e8df5025c48958e1b8bacee947fc85f8f4f272b1b3d9321ed"
        );
    }
}
