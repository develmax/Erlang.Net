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
            "6bf4dba4732d10d4a6cc7caaedb2b03103a85ecac526daf4207341423e675492"
        );
    }
}
