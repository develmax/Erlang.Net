namespace Erlang.Tests;

internal static class BeamClosedTaggedAtomGuardChecks
{
    internal const string TestName = "compiler/beam/selects-distinct-atom-guards-after-a-common-tag-check";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_closed_tagged_atom_guard).
            -export([probe/0, select/1, same/1, observed/1]).

            select({tag,K,V}) when K =:= omega -> {last,V};
            select({tag,K,V}) when K =:= alpha -> {first,V};
            select(_) -> no.
            same({tag,K,V}) when K =:= alpha; K =:= omega -> V;
            same(_) -> no.
            observed({tag,K,V}=T) when K =:= omega -> {K,T,V};
            observed({tag,K,V}) when K =:= alpha -> {K,V};
            observed(T) -> T.

            probe() ->
                A = {tag,alpha,a}, B = {tag,omega,b}, {first,a} = select(A), {last,b} = select(B),
                no = select({other,alpha,x}), no = select({tag,unknown,x}),
                a = same(A), b = same(B), {omega,B,b} = observed(B), {alpha,a} = observed(A),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closed_tagged_atom_guard",
            source,
            "4058e1b6e415c8159db7f46cf78954d2620b29eb7f0a04b151839c404bf0d500"
        );
    }
}
