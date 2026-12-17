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
            "ab182f82d7c05e2e42a93f6a97d8d85a3b5a2c850b9e2be60e75721a820ae371"
        );
    }
}
