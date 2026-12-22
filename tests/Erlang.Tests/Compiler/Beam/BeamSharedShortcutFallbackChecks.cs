namespace Erlang.Tests;

internal static class BeamSharedShortcutFallbackChecks
{
    internal const string TestName = "compiler/beam/shares-a-literal-fallback-across-a-shortcut-case";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_shared_shortcut_fallback).
            -export([probe/0, shortcut/2, retain/2]).

            shortcut(Opt, Value) ->
                V = case Opt of opt -> case Value of {ok,X} -> X; _ -> base end;
                                _ -> base end,
                finish(id(V)).
            retain(Opt, Value) ->
                V = case Opt of opt -> id(Value); _ -> base end,
                {finish(V),Opt,Value}.
            finish(X) -> {result,X}.
            id(X) -> X.

            probe() ->
                {result,a} = shortcut(opt,{ok,a}), {result,base} = shortcut(opt,bad),
                {result,base} = shortcut(no,{ok,x}), {{result,x},opt,x} = retain(opt,x),
                {{result,base},none,x} = retain(none,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_shortcut_fallback",
            source,
            "005ce163c23c710a3e301f0d37ef9e2a991dd9d5dc6c1c60fb69e44b9187dea8"
        );
    }
}
