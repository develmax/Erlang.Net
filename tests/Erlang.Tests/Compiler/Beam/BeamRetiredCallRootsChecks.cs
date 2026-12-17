namespace Erlang.Tests;

internal static class BeamRetiredCallRootsChecks
{
    internal const string TestName = "compiler/beam/orders-existing-retired-y-roots-at-ordinary-calls";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retired_call_roots).
            -export([probe/0, retire/3, kept/3]).

            retire(A,B,C) -> P = pair(A,B), Q = pair(B,C), {id(P),Q}.
            kept(A,B,C) -> P = pair(A,B), Q = pair(B,C), {id(P),Q,A,B,C}.
            pair(A,B) -> {A,B}.
            id(X) -> X.

            probe() ->
                {{a,b},{b,c}} = retire(a,b,c), {{a,b},{b,c},a,b,c} = kept(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retired_call_roots",
            source,
            "b9ba8de428caca52d5bd9b345463dd2b484b131443e1e95946637c0fee64521b"
        );
    }
}
