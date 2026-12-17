namespace Erlang.Tests;

internal static class BeamTerminalUpdatedRecordChecks
{
    internal const string TestName = "compiler/beam/retains-updated-record-for-terminal-tuple";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_updated_record).
            -export([probe/0, wrap/2, preserve/2, changed/3]).

            -record(reuse,{a,b}).
            wrap(T, B) -> Q = id(B), {wrapped,T#reuse{b=Q}}.
            preserve(T, B) -> Q = id(B), {T,T#reuse{b=Q}}.
            changed(T, A, B) -> {id(A),T#reuse{a=A,b=B},B}.
            id(X) -> X.

            probe() ->
                R = #reuse{a=1,b=2}, {wrapped,{reuse,1,3}} = wrap(R,3),
                {R,{reuse,1,3}} = preserve(R,3), {4,{reuse,4,5},5} = changed(R,4,5),
                {'EXIT',{{badrecord,no},_}} = (catch wrap(no,3)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_updated_record",
            source,
            "f97fe92d349199c2a3407fda89dd13bf4455f63d7be1bbe10a314df559771957"
        );
    }
}
