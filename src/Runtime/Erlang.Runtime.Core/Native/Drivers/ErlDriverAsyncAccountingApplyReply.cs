namespace Erlang;

internal sealed record ErlDriverAsyncAccountingApplyReply(
    int Version,
    string Profile,
    ulong Epoch,
    string Generation,
    ulong Token,
    string Action,
    ErlDriverAsyncAccountingRow[] Rows
);
