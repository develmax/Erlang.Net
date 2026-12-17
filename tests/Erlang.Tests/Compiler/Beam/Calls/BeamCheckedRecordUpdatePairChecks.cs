namespace Erlang.Tests;

internal static class BeamCheckedRecordUpdatePairChecks
{
    internal const string TestName = "compiler/beam/forwards-checked-call-pair-across-record-update";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_record_update_pair).
            -export([probe/0, update/2, retain/2]).

            -record(state,{key,value}).
            update(S, X) ->
                case id(X) of {A,B} -> finish(S#state{value=A},B); _ -> {reject,S} end.
            retain(S, X) ->
                {A,B} = T = id(X), {finish(S#state{value=A},B),T,S}.
            finish(S,B) -> {S,B}.
            id(X) -> X.

            probe() ->
                R = #state{key=k,value=old}, {{state,k,a},b} = update(R,{a,b}),
                {reject,R} = update(R,bad), {{{state,k,a},b},{a,b},R} = retain(R,{a,b}),
                {'EXIT',{{badrecord,wrong},_}} = (catch update(wrong,{a,b})),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_record_update_pair",
            source,
            "60df445a04ca6ff0d2b0830aea0870fe33f5a8325790bfcaf99665f7926ed831"
        );
    }
}
