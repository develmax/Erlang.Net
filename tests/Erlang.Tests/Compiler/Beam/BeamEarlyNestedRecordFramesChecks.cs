namespace Erlang.Tests;

internal static class BeamEarlyNestedRecordFramesChecks
{
    internal const string TestName = "compiler/beam/checks-nested-record-before-allocating-branch";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_early_nested_record_frames).
            -export([probe/0, inner/2, keep/2]).

            -record(inner,{field}).
            -record(outer,{item}).
            inner(#outer{item=#inner{field=V}}, P) -> {id(V),P};
            inner(#outer{item=Bad}, P) -> {bad,Bad,P};
            inner(X, _) -> {outer,X}.
            keep(#outer{item=#inner{field=V}}=T, P) -> {id(P),T,V};
            keep(X, P) -> {X,P}.
            id(X) -> X.

            probe() ->
                T = #outer{item=#inner{field=f}}, {f,k} = inner(T,k),
                {bad,broken,k} = inner({outer,broken},k), {outer,bad} = inner(bad,k),
                {p,T,f} = keep(T,p), {bad,p} = keep(bad,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_early_nested_record_frames",
            source,
            "ca0b921f1a72a4beb2298f184a32d003b1091b942b37da07b21542fd4f2581af"
        );
    }
}
