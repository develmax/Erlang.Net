namespace Erlang.Tests;

internal static class BeamFinalAssemblyTablesChecks
{
    internal const string TestName = "compiler/beam/orders-tables-from-final-physical-instructions";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_final_assembly_tables).
            -export([probe/0, items/2, reverse/2, typed/1, choice/1]).

            items(A, B) -> {fun(X) -> {early,X,A} end,fun(Y) -> {late,B,Y} end}.
            reverse(A, B) ->
                F = fun(X) -> {early,X,A} end, G = fun(Y) -> {late,B,Y} end,
                {G,F}.
            typed(M) when is_map(M) -> map_size(M);
            typed(I) when is_integer(I) -> I+1;
            typed(_) -> no.
            choice(early) -> remote_early:start({tag,[first]});
            choice(late) -> remote_late:finish({tag,[last]});
            choice(_) -> none.

            probe() ->
                {F,G} = items(a,b), {early,c,a} = F(c), {late,b,d} = G(d),
                {H,I} = reverse(a,b), {late,b,e} = H(e), {early,f,a} = I(f),
                1 = typed(#{x=>y}), 3 = typed(2), no = typed(none), none = choice(other),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_final_assembly_tables",
            source,
            "e0188595fcc33e030c31442dd5c984f59780ab089db07dabd5833f5b44baeafb",
            "remote_early",
            "remote_late"
        );
        await CheckTypes();
        await CheckSingleClosure();
    }

    private static async Task CheckTypes()
    {
        const string source = """
            -module(beam_final_assembly_tables_types).
            -export([probe/0, select/1]).

            select(M) when is_map(M) -> {map,map_size(M)};
            select(L) when is_list(L) -> {list,length(L)};
            select(I) when is_integer(I), I>0 -> {pos,I+1};
            select(X) -> {other,X}.

            probe() ->
                {map,1} = select(#{x=>v}), {list,2} = select([x,y]),
                {pos,3} = select(2), {other,-1} = select(-1),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_final_assembly_tables_types",
            source,
            "9a24985af1176c8a98b5f607d9a6f5e169fcab4d59d7c182e57d1442afc27c39"
        );
    }

    private static async Task CheckSingleClosure()
    {
        const string source = """
            -module(beam_final_assembly_tables_one).
            -export([probe/0, capture/1]).

            capture({ok,T}) -> fun(X) -> {T,X} end;
            capture(_) -> no.

            probe() ->
                F = capture({ok,k}), {k,x} = F(x), no = capture(wrong),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_final_assembly_tables_one",
            source,
            "2346ed1bb0c384df59277112b3da9fb44f4ca8bd9220eae246b83a5bb3f28ab0"
        );
    }
}
