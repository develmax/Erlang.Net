namespace Erlang.Tests;

internal static class BeamPreCallFrameAliasChecks
{
    internal const string TestName = "compiler/beam/removes-precall-frame-aliases-without-crossing-gc";
    internal const string CollectorTestName = "compiler/beam/retains-precall-aliases-at-one-collector";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_pre_call_frame_alias).
            -export([probe/0, alias/2, typed/2, joined/3]).

            alias(A,B) -> K = A, V = id(B), {K,V,A}.
            typed(A,B) when is_integer(A) -> V = id(B), {A+1,V,A};
            typed(A,B) -> {other,A,B}.
            joined(A,B,C) ->
                K = case C of true -> A; false -> B end,
                V = id(C), {A,V,K}.
            id(X) -> X.

            probe() ->
                {a,b,a} = alias(a,b), {3,p,2} = typed(2,p), {other,2.0,p} = typed(2.0,p),
                {a,true,a} = joined(a,b,true), {a,false,b} = joined(a,b,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_pre_call_frame_alias",
            source,
            "571fae5e135a1523a61bca2d4e0c96dd32d3a6c56e33eb0fc870d469080783b5"
        );
        await BeamPreCallClosureDestinationChecks.Run();
    }

    internal static async Task RunCollectors()
    {
        const string source = """
            -module(beam_pre_call_frame_alias_gc).
            -export([probe/0, collect/2, heap/2, retained/2]).

            collect(A,B) -> N = A+1, R = id(B), {N,R,A}.
            heap(A,B) -> V = [A,B], R = id(V), {R,V,A}.
            retained(A,B) -> R = id(B), N = A+1, {N,R,A,B}.
            id(X) -> X.

            probe() ->
                A = 1 bsl 80, N = A+1, {N,b,A} = collect(A,b),
                {[a,b],[a,b],a} = heap(a,b), {N,b,A,b} = retained(A,b),
                {'EXIT',{badarith,_}} = (catch collect(no,b)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_pre_call_frame_alias_gc",
            source,
            "1eb8e506f08949941521aca1c435006d4cc0e3e1a1b07545226ce61b8a51bef1"
        );
    }
}
