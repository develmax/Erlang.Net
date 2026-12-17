namespace Erlang.Tests;

internal static class BeamTerminalProjectionCarrierChecks
{
    internal const string TestName = "compiler/beam/reuses-a-checked-carrier-for-its-terminal-projection";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_projection_carrier).
            -export([probe/0, terminal/1, original/1, recover/1]).

            terminal({tag,[H|_]}) -> {ok,H};
            terminal({tag,[]}) -> empty;
            terminal(_) -> no.
            original({tag,[H|T]}=R) -> {H,T,R};
            original(T) -> {other,T}.
            recover({tag,{A,B}}) -> [B,A];
            recover({tag,E}) -> {error,E};
            recover(T) -> {reject,T}.

            probe() ->
                {ok,a} = terminal({tag,[a]}), empty = terminal({tag,[]}), no = terminal({tag,value}),
                T = {tag,[h|t]}, {h,t,T} = original(T), {other,no} = original(no),
                [b,a] = recover({tag,{a,b}}), {error,no} = recover({tag,no}), {reject,no} = recover(no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_projection_carrier",
            source,
            "e79bc593c2a71b735a4f7a1a17289aaad9a6412d17fecca8b53a78c0a7cc21ef"
        );
    }
}
