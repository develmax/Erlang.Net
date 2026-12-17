namespace Erlang.Tests;

internal static class BeamTaggedGuardRetryChecks
{
    internal const string TestName = "compiler/beam/shares-a-checked-tuple-across-a-guard-retry";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_tagged_guard_retry).
            -export([probe/0, retry/2, kept/2, changed/2]).

            retry({tag,A,B},X) when X =:= A -> {first,B};
            retry({tag,A,B},X) when X =:= B -> {second,A};
            retry(T,_) -> {other,T}.
            kept({tag,A,_}=T,A) -> {A,T};
            kept({tag,_,B}=T,B) -> {B,T};
            kept(X,Y) -> {X,Y}.
            changed(T,X) -> case T of {tag,A,_} when A =:= X -> A; _ -> retry(X,T) end.

            probe() ->
                T = {tag,a,b}, {first,b} = retry(T,a), {second,a} = retry(T,b),
                {other,T} = retry(T,c), {other,bad} = retry(bad,x), {b,T} = kept(T,b),
                a = changed(T,a), {first,q} = changed(p,{tag,p,q}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_tagged_guard_retry",
            source,
            "6a4a021790a54f3c1d3c37324b4925a45b0f509e189309f0aa1a4c9b3628ede8"
        );
    }
}
