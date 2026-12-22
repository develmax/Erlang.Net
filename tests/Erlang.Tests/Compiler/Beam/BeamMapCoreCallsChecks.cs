namespace Erlang.Tests;

internal static class BeamMapCoreCallsChecks
{
    internal const string TestName = "compiler/beam/lowers-static-map-aliases";
    private const string Fixture = "beam_map_core_calls.erl";
    private const string WrongImage = "Static maps calls must have the same BEAM as the Core equivalents.";
    private const string Source = """
        -module(beam_map_core_calls).
        -export([value/2, contains/2, count/1, empty/0, default_field/0]).
        -record(box, {items = maps:new()}).
        value(K, M) -> maps:get(K, M).
        contains(K, M) -> maps:is_key(K, M).
        count(M) -> maps:size(M).
        empty() -> maps:new().
        default_field() -> #box{}.
        """;

    internal static async Task Run()
    {
        string core = Source.Replace("maps:get", "erlang:map_get", StringComparison.Ordinal)
            .Replace("maps:is_key", "erlang:is_map_key", StringComparison.Ordinal)
            .Replace("maps:size", "erlang:map_size", StringComparison.Ordinal)
            .Replace("maps:new()", "#{}", StringComparison.Ordinal);
        if (!BeamCompilerOracle.CompileAndCompare(Source, Fixture).SequenceEqual(BeamCompilerOracle.CompileAndCompare(core, Fixture)))
        {
            throw new InvalidOperationException(WrongImage);
        }

        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_map_core_calls).
            -export([probe/0, lookup/2, dynamic/3, other/2, variable/3]).
            -import(maps,[get/2]).

            lookup(K,M) -> get(K,M).
            dynamic(Mod,K,M) -> Mod:get(K,M).
            other(K,M) -> other:get(K,M).
            variable(Fun,K,M) -> erlang:Fun(K,M).

            probe() ->
                one = lookup(key,#{key=>one}),
                {'EXIT',{undef,_}} = catch dynamic(erlang,key,#{key=>two}),
                three = variable(map_get,key,#{key=>three}),
                {'EXIT',{{badkey,missing},_}} = catch lookup(missing,#{}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_map_core_calls",
            source,
            "705317a560ceba8d7d9728ae0b07625f085008813ca6b34b18e559dec6308322",
            "other"
        );
    }
}
