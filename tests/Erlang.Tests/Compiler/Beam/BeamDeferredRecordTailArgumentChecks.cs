namespace Erlang.Tests;

internal static class BeamDeferredRecordTailArgumentChecks
{
    internal const string TestName = "compiler/beam/defers-checked-record-fields-through-guards-to-tail-arguments";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_deferred_record_tail_argument).
            -export([probe/0, tail/2, retained/2]).

            -record(pair,{key,value}).
            tail(#pair{key=K,value=V}, X) when is_atom(K), X > 0 -> finish(V,X);
            tail(R, X) -> {reject,R,X}.
            retained(#pair{key=K,value=V}=R, X) when K =:= X -> finish({R,V},X);
            retained(R, X) -> finish(R,X).
            finish(A,B) -> {A,B}.

            probe() ->
                R = #pair{key=a,value=b}, {b,2} = tail(R,2), {reject,R,0} = tail(R,0),
                {reject,no,1} = tail(no,1), {{R,b},a} = retained(R,a), {R,c} = retained(R,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_deferred_record_tail_argument",
            source,
            "3dbb775bbcbe2e13ae07f3dacdd2207bd160320d6e1ace5141f4e3efcaa06577"
        );
    }
}
