namespace Erlang.Tests;

internal static class BeamCheckedCallMatchForwardingChecks
{
    internal const string TestName = "compiler/beam/forwards-protected-call-result-through-checked-projection";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_call_match_forwarding).
            -export([probe/0, checked/1, kept/1, protected/1]).

            checked(X) -> {ok,V} = produce(X), finish(V).
            kept(X) -> {ok,V}=R = produce(X), {finish(V),R}.
            protected(X) ->
                try produce(X) of {ok,V} -> finish(V); T -> {reject,T}
                catch throw:R -> {caught,R} end.
            produce({raise,V}) -> throw(V);
            produce(X) -> X.
            finish(V) -> {done,V}.

            probe() ->
                {done,v} = checked({ok,v}), {'EXIT',{{badmatch,wrong},_}} = (catch checked(wrong)),
                {{done,v},{ok,v}} = kept({ok,v}), {done,a} = protected({ok,a}),
                {reject,other} = protected(other), {caught,why} = protected({raise,why}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_call_match_forwarding",
            source,
            "bdf3150b56f6c35056e54642be8b1650bb20f422d3f0c8487738178f1f9b7cae"
        );
    }
}
