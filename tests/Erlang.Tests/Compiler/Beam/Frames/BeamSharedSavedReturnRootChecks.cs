namespace Erlang.Tests;

internal static class BeamSharedSavedReturnRootChecks
{
    internal const string TestName = "compiler/beam/clears-dead-roots-before-a-shared-saved-return";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_shared_saved_return_root).
            -export([probe/0, retire/2, read/2, keep/2]).

            retire(X,P) -> V = id(X), case P of a -> effect(X); _ -> effect(P) end, V.
            read(X,P) -> V = id(X), case P of a -> effect(P); _ -> effect(X) end, {V,P}.
            keep(X,P) -> V = id(X), W = case P of a -> id(P); _ -> V end, {W,V,X}.
            id(X) -> {value,X}.
            effect(X) -> put(last,X).

            probe() ->
                {value,x} = retire(x,a), x = erase(last), {value,x} = retire(x,b), b = erase(last),
                {{value,x},b} = read(x,b), x = erase(last), {{value,a},{value,x},x} = keep(x,a),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_saved_return_root",
            source,
            "f976a046d983d3bbb0c560fc1a66a5bb53f2d766d89325e3f33401736bf603be"
        );
    }
}
