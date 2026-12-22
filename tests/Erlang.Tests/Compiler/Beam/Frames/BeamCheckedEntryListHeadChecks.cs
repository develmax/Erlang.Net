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
            "7a8af0600c9002187ec5ea267e39262dd96c0513ebe864ab2d451c257062719d"
        );
    }
}
