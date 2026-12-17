namespace Erlang.Tests;

internal static class BeamOverwrittenHandlerSlotChecks
{
    internal const string TestName = "compiler/beam/omits-copies-overwritten-by-handler-installation";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_overwritten_handler_slot).
            -export([probe/0, handler/2, other/2, separated/2]).

            handler(A,B) -> V = id(A), try element(1,B) catch error:_ -> V end.
            other(A,B) -> V = id(A), try {V,element(1,B)} catch error:R -> {V,R,B} end.
            separated(A,B) ->
                V = id(A),
                put(before_try,V),
                try element(1,B) catch error:_ -> V end.
            id(X) -> X.

            probe() ->
                b = handler(a,{b}), a = handler(a,bad), {a,b} = other(a,{b}),
                {a,badarg,bad} = other(a,bad), x = separated(x,bad), x = erase(before_try),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_overwritten_handler_slot",
            source,
            "611fb89aa00faa820ad54d89da0984b0cfd0cbe858c58607c7431daf513600f8"
        );
    }
}
