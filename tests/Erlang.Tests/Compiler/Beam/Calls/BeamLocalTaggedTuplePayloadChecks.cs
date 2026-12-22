namespace Erlang.Tests;

internal static class BeamLocalTaggedTuplePayloadChecks
{
    internal const string TestName = "compiler/beam/proves-matching-local-tagged-payload-shapes";

    internal static async Task Run()
    {
        const string original = """
            -module(local_payload_fixture).
            -export([entry/1]).
            entry(Input) -> tagged(Input).
            tagged([_ | Rest]) -> tagged(Rest);
            tagged([]) -> {ok,pair({first,second})};
            tagged(_) -> {error,no_value}.
            pair({A,B}=Both) -> if A =:= B -> {A,B}; true -> Both end.
            """;
        const string file = "local_payload_fixture.erl";
        BeamCompilerOracle.CompileAndCompare(original, file);
        string mixed = original.Replace("{error,no_value}", "{ok,no_value}", StringComparison.Ordinal);
        string external = original.Replace("true -> Both", "true -> external_probe:untyped()", StringComparison.Ordinal);
        BeamCompilerOracle.CompileAndCompare(mixed, file);
        BeamCompilerOracle.CompileAndCompare(external, file);

        const string source = """
            -module(beam_local_tagged_tuple_payload).
            -export([probe/0, entry/1, unproven/1, consume/1]).

            entry(Input) -> tagged(Input).
            tagged([_ | Rest]) -> tagged(Rest);
            tagged([]) -> {ok,pair({first,second})};
            tagged(_) -> {error,no_value}.
            pair({A,B}=Both) -> if A =:= B -> {A,B}; true -> Both end.
            unproven([]) -> {ok,pair({first,second})};
            unproven(_) -> {ok,no_value}.
            consume(Input) ->
                case unproven(Input) of {ok,{A,B}} -> {B,A}; {ok,Other} -> {not_pair,Other} end.

            probe() ->
                {ok,{first,second}} = entry([a,b]), {error,no_value} = entry(no),
                {second,first} = consume([]), {not_pair,no_value} = consume(no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_local_tagged_tuple_payload",
            source,
            "6b9b783f0ae159be1e3a879c610832dc4ff3b0546092dfc2ede3c46d2a58b8e0"
        );
    }
}
