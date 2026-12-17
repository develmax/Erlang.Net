namespace Erlang.Tests;

internal static class BeamDirectTupleStoreChecks
{
    internal const string TestName = "compiler/beam/stores-post-call-tuple-directly-when-the-result-register-dies";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_direct_tuple_store).
            -export([probe/0, store/2, observe/2, overwritten/2]).

            store(X,P) -> V = id(X), T = {2,V}, R = id(P), {T,R}.
            observe(X,P) -> V = id(X), T = {2,V}, R = id(P), {T,R,V}.
            overwritten(X,P) -> V = id(X), T = {2,V}, R = id(T), {T,R,P}.
            id(X) -> X.

            probe() ->
                {{2,x},p} = store(x,p), {{2,x},p,x} = observe(x,p),
                {{2,x},{2,x},p} = overwritten(x,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_direct_tuple_store",
            source,
            "df6ccdd9684818bc9872ecd1cb95e319ce416a17a8e4665a081bc88354902536"
        );
    }
}
