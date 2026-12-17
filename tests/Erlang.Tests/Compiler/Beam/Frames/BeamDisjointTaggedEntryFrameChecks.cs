namespace Erlang.Tests;

internal static class BeamDisjointTaggedEntryFrameChecks
{
    internal const string TestName = "compiler/beam/splits-disjoint-tagged-entry-call-frames";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_disjoint_tagged_entry_frame).
            -export([probe/0, entry/2, joined/2, nested/2]).

            entry({a,X},P) -> {id(X),P};
            entry({b,X},P) -> {id(P),X};
            entry(T,P) -> {T,P}.
            joined(T,P) ->
                A = case T of {a,X} -> id(X); {b,X} -> id({X,P}); _ -> none end,
                {id(A),T,P}.
            nested({a,{b,X}},P) -> {id(X),id(P)};
            nested(T,P) -> {T,P}.
            id(X) -> X.

            probe() ->
                {x,p} = entry({a,x},p), {p,x} = entry({b,x},p), {bad,p} = entry(bad,p),
                {{x,p},{b,x},p} = joined({b,x},p), {none,no,p} = joined(no,p),
                {x,p} = nested({a,{b,x}},p), {{a,no},p} = nested({a,no},p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_disjoint_tagged_entry_frame",
            source,
            "9023b5a40d6cced30f6707cc3847e7e346f14796f86766e266036898db7e246f"
        );
    }
}
