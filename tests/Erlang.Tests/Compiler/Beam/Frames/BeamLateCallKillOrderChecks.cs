namespace Erlang.Tests;

internal static class BeamLateCallKillOrderChecks
{
    internal const string TestName = "compiler/beam/orders-late-argument-zero-after-independent-frame-kills";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_late_call_kill_order).
            -export([probe/0, order/3, retained/3, dependent/3]).

            order(A,B,C) -> V = id(C), call(A,V,B).
            retained(A,B,C) -> V = id(C), {call(A,V,B),A,B}.
            dependent(A,B,C) -> V = id(C), call(V,{V,B},A).
            call(A,B,C) -> {A,B,C}.
            id(X) -> X.

            probe() ->
                {a,c,b} = order(a,b,c), {{a,c,b},a,b} = retained(a,b,c),
                {c,{c,b},a} = dependent(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_late_call_kill_order",
            source,
            "46fa38dbc388808210f6a0831036a831910536239d612f2d3d5f110af990d8aa"
        );
    }
}
