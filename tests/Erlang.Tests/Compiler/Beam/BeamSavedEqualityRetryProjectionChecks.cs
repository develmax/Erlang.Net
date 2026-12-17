namespace Erlang.Tests;

internal static class BeamSavedEqualityRetryProjectionChecks
{
    internal const string TestName = "compiler/beam/shares-a-saved-field-on-an-exclusive-equality-retry";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_saved_equality_retry_projection).
            -export([probe/0, retry/2, kept/2]).

            retry({tag,A,B}, X) ->
                case id(X) of A -> {first,A}; B -> {second,A}; _ -> no end;
            retry(_, _) -> invalid.
            kept({tag,A,B}=T, X) ->
                case id(X) of A -> {T,B}; B -> {T,A}; V -> {V,T} end.
            id(X) -> X.

            probe() ->
                T = {tag,a,b}, {first,a} = retry(T,a), {second,a} = retry(T,b),
                no = retry(T,x), invalid = retry(bad,x), {first,1} = retry({tag,1,1.0},1),
                {second,1} = retry({tag,1,1.0},1.0), {T,a} = kept(T,b), {x,T} = kept(T,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_saved_equality_retry_projection",
            source,
            "aae92cd030bba716710db96cd0cedcfe91a8a66860d7f3b6a64da256b54e97b1"
        );
    }
}
