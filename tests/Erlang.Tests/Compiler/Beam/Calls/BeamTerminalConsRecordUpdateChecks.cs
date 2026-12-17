namespace Erlang.Tests;

internal static class BeamTerminalConsRecordUpdateChecks
{
    internal const string TestName = "compiler/beam/forwards-a-terminal-cons-to-its-record-update";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_cons_record_update).
            -export([probe/0, update/2, kept/2, tail/2]).

            -record(state,{data,extra}).
            update(R,X) -> L = [X|R#state.data], R#state{data=L}.
            kept(R,X) -> L = [X|R#state.data], {R#state{data=L},R,L}.
            tail(R,X) -> [_|T] = R#state.data, R#state{data=[X|T],extra=X}.

            probe() ->
                R = {state,[a,b],e}, N = {state,[x,a,b],e}, N = update(R,x),
                {N,R,[x,a,b]} = kept(R,x), {state,[x,b],x} = tail(R,x),
                {'EXIT',{{badrecord,no},_}} = (catch update(no,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_cons_record_update",
            source,
            "7b18609bd26a2edab1952dc65a8e56a810becceef384b3f4bd469a6f4cec77e9"
        );
    }
}
