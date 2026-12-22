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
            "e55e57c2809d094f3687f05083977e644429d4b8a28af5575347eea205aec8d9",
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
            "3a8b8ffdedfaa6c9855bc2da13ab13f995bef32ede60cdd8b4bcea39ea7c688d"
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
            "831eae4572289159bd28b6c102f1ddc03949749eaa1de9ac298164b995ed3121"
        );
    }
}
