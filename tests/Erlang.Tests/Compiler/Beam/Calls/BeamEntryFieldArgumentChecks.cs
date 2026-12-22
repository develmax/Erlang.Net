namespace Erlang.Tests;

internal static class BeamEntryFieldArgumentChecks
{
    internal const string TestName = "compiler/beam/keeps-the-original-tuple-root-through-entry-allocation";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_entry_field_argument).
            -export([probe/0, pass/2, saved/2, delayed/2]).

            pass({A,B}, X) -> finish(A,id(B),X).
            saved({A,B}=T, X) -> finish(A,id(B),{X,T}).
            delayed(T, X) -> V = id(X), finish(element(1,T),V,T).
            finish(A,B,C) -> {A,B,C}.
            id(X) -> X.

            probe() ->
                T = {a,b}, {a,b,x} = pass(T,x), {a,b,{x,T}} = saved(T,x),
                {a,x,T} = delayed(T,x), {'EXIT',{badarg,_}} = (catch delayed(no,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_entry_field_argument",
            source,
            "56e44e25aa336d8e5a725528870a757ff2769a36a4ee1f62db9c4e7773f26217"
        );
    }
}
