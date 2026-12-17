namespace Erlang.Tests;

internal static class BeamCheckedEntryListHeadChecks
{
    internal const string TestName = "compiler/beam/removes-dead-list-heads-before-allocating-call-frames";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_entry_list_head).
            -export([probe/0, tail/2, head/2, retained/2]).

            tail([_|T],P) -> {id(P),T};
            tail(_,P) -> {no,P}.
            head([H|T],P) -> {id(P),H,T}.
            retained([_|T]=L,P) -> {id(T),L,P};
            retained(X,P) -> {id(P),X}.
            id(X) -> X.

            probe() ->
                {p,t} = tail([h|t],p), {no,p} = tail([],p), {no,p} = tail(bad,p),
                {p,h,t} = head([h|t],p), {t,[h|t],p} = retained([h|t],p), {p,no} = retained(no,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_entry_list_head",
            source,
            "5a3530136fcef19ae11c2e74da281d919fdcb1207ce86c0ef9caa72824fa29f0"
        );
    }
}
