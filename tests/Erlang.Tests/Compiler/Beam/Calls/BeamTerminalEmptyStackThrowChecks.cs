namespace Erlang.Tests;

internal static class BeamTerminalEmptyStackThrowChecks
{
    internal const string TestName = "compiler/beam/exits-the-frame-on-a-proven-empty-stack-throw";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_empty_stack_throw).
            -export([probe/0, terminal/1, protected/1, resume/1, rethrow/1]).

            terminal(V) -> X = id(V), erlang:raise(throw,X,[]).
            protected(V) -> try terminal(V) catch throw:R -> {caught,R} end.
            resume(V) -> R = catch terminal(V), {continued,R,V}.
            rethrow(V) ->
                try throw(V) catch C:R:S -> erlang:raise(C,R,S) end.
            id(X) -> X.

            probe() ->
                v = (catch terminal(v)), {caught,z} = protected(z),
                {continued,a,a} = resume(a), x = (catch rethrow(x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_empty_stack_throw",
            source,
            "beeca0be980c6f33ef2aa7ef79f565b16a69a7e622e78cc611619aea825d66ec"
        );
    }
}
