namespace Erlang.Tests;

internal static class BeamTerminalTryLandingCopiesChecks
{
    internal const string TestName = "compiler/beam/removes-dead-terminal-try-copies-in-sibling-handlers";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_try_landing_copies).
            -export([probe/0, siblings/2, reason/2]).

            siblings(first,X) -> try length(X) catch error:_ -> first_error end;
            siblings(second,X) -> try element(1,X) catch error:_ -> second_error end.
            reason(first,X) -> try length(X) catch error:_ -> first_error end;
            reason(second,X) -> try element(1,X) catch error:R -> {second_error,R} end.

            probe() ->
                2 = siblings(first,[a,b]), first_error = siblings(first,none),
                a = siblings(second,{a}), second_error = siblings(second,none),
                first_error = reason(first,none), {second_error,badarg} = reason(second,none),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_try_landing_copies",
            source,
            "4e8cc35685476b286e9a8fab4269d58ef67588eef3db43e9da86c02830e806d1"
        );
    }
}
