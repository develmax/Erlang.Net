namespace Erlang.Tests;

internal static class BeamEntryTupleFunctionCallChecks
{
    internal const string TestName = "compiler/beam/schedules-checked-entry-tuple-operands-after-frame-allocation";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_entry_tuple_function_call).
            -export([probe/0, call/2, retained/2, switched/2]).

            call({F,A},P) when is_function(F,1) -> {F(A),P};
            call(T,P) -> {reject,T,P}.
            retained({F,A}=T,P) -> {F(P),A,T}.
            switched({F,A},P) -> {F(A,P),A,P}.

            probe() ->
                F = fun(V) -> {result,V} end, {{result,a},p} = call({F,a},p),
                {reject,{no,a},p} = call({no,a},p), {reject,bad,p} = call(bad,p),
                {{result,p},a,{F,a}} = retained({F,a},p),
                {{p,a},a,p} = switched({fun(A,B) -> {B,A} end,a},p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_entry_tuple_function_call",
            source,
            "2db76ae8c2c2a6ba5e4a6eb343e1bda261d9c916291512590cc794fc21a23259"
        );
    }
}
