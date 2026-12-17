namespace Erlang.Tests;

internal static class BeamLiteralRecordLeafChecks
{
    internal const string TestName = "compiler/beam/keeps-literal-record-leaf-and-badrecord-in-x";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_literal_record_leaf).
            -export([probe/0, literal/1, dynamic/2, other/1]).

            -record(state,{v}).
            literal(R) -> R#state{v=new_value}.
            dynamic(R,V) -> R#state{v=V}.
            other({ok,R}) -> {ok,R#state{v=new_value}};
            other(T) -> {error,T}.

            probe() ->
                R = {state,old}, N = {state,new_value}, N = literal(R),
                {state,x} = dynamic(R,x), {ok,N} = other({ok,R}), {error,bad} = other(bad),
                {'EXIT',{{badrecord,wrong},_}} = (catch literal(wrong)),
                {'EXIT',{{badrecord,{state}},_}} = (catch other({ok,{state}})),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_literal_record_leaf",
            source,
            "119ada82797a8b4badeab6822ca01a8358d8f786496054db019790b78dcaabf7"
        );
    }
}
