namespace Erlang.Tests;

internal static class BeamClosedSelectReturnChecks
{
    internal const string TestName = "compiler/beam/shares-dominated-short-returns-after-catch";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_closed_select_return).
            -export([probe/0, relay/1, direct/1]).

            relay(X) ->
                case catch choose(X) of
                    uno -> ok;
                    dos -> ok;
                    Other -> {unexpected,Other}
                end.
            direct(uno) -> ok;
            direct(dos) -> alternate;
            direct(Other) -> Other.
            choose({raise,X}) -> throw(X);
            choose(X) -> X.

            probe() ->
                ok = relay(uno), ok = relay({raise,dos}), {unexpected,x} = relay(x),
                ok = direct(uno), alternate = direct(dos), unknown = direct(unknown),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closed_select_return",
            source,
            "7a419d44170e4ee625ccc965fb4bf630d98a89555b35d3924ebf09eac54fa0d0"
        );
    }
}
