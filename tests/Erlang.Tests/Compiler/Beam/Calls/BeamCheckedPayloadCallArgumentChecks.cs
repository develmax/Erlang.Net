namespace Erlang.Tests;

internal static class BeamCheckedPayloadCallArgumentChecks
{
    internal const string TestName = "compiler/beam/forwards-a-checked-payload-before-an-owned-catch";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_payload_call_argument).
            -export([probe/0, forward/2, retain/2, compare/2]).

            forward({ok,V},X) -> catch consume(V,X);
            forward(T,_) -> {reject,T}.
            retain({ok,V}=T,X) -> R = catch consume(V,X), {R,T,V}.
            compare({ok,V},V) -> catch consume(V,comparison);
            compare({ok,V},X) -> {alternate,V,X}.
            consume(V,raise) -> throw({reason,V});
            consume(V,X) -> {V,X}.

            probe() ->
                {v,x} = forward({ok,v},x), {reason,v} = forward({ok,v},raise),
                {reject,no} = forward(no,x), {{reason,v},{ok,v},v} = retain({ok,v},raise),
                {v,comparison} = compare({ok,v},v), {alternate,v,x} = compare({ok,v},x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_payload_call_argument",
            source,
            "a230c99d15e671e2a788ce2da1e2fef82176747fdfd4cf972070ba78d18fe402"
        );
    }
}
