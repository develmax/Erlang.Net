namespace Erlang.Tests;

internal static class BeamRepeatedBinaryContextLoadChecks
{
    internal const string TestName = "compiler/beam/keeps-live-binary-context-across-adjacent-field-reads";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_repeated_binary_context_load).
            -export([probe/0, fields/1, retry/1, retained/1]).

            fields(<<A:8,B:16,C:8,T/binary>>) -> {A,B,C,T};
            fields(_) -> short.
            retry(<<1:8,N:8,B:N/binary>>) -> {data,B};
            retry(<<1:8,T/binary>>) -> {retry,T};
            retry(B) -> {other,B}.
            retained(<<A:8,B:8,T/binary>>=All) -> {B,A,T,All}.

            probe() ->
                {1,515,4,<<5>>} = fields(<<1,2,3,4,5>>), short = fields(<<1>>),
                {data,<<9>>} = retry(<<1,1,9>>), {retry,<<2,9>>} = retry(<<1,2,9>>),
                {other,<<2>>} = retry(<<2>>), {2,1,<<3>>,<<1,2,3>>} = retained(<<1,2,3>>),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_repeated_binary_context_load",
            source,
            "8a15f2bed96c42909bbd6450b4d3d6710f0cd6731d7ee284bdffe26859328c62"
        );
    }
}
