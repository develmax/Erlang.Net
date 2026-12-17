namespace Erlang.Tests;

internal static class BeamCheckedCallProjectionFrameChecks
{
    internal const string TestName = "compiler/beam/keeps-checked-payload-carrier-rooted-at-call-entry";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_call_projection_frame).
            -export([probe/0, entry/2, kept/2, alternate/2, remote/2]).

            entry({ok,A,B},P) -> {id(P),A,B};
            entry(T,_) -> error({bad,T}).
            kept({ok,A,B}=T,P) -> {id(A),B,P,T}.
            alternate({ok,A,_},P) -> {id(P),A};
            alternate(T,P) -> {reject,T,P}.
            remote({ok,A,B},P) -> {id(P),B,A};
            remote(X,_) -> other_module:error(X).
            id(X) -> X.

            probe() ->
                T = {ok,a,b}, {p,a,b} = entry(T,p), {a,b,p,T} = kept(T,p),
                {'EXIT',{{bad,no},_}} = (catch entry(no,p)), {reject,no,p} = alternate(no,p),
                {p,a} = alternate(T,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_call_projection_frame",
            source,
            "ef99a4a252f56bfaabbec37c73ed2a59e2c7fafbf240e1cf34e9cca0108639ea"
        );
    }
}
