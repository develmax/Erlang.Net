namespace Erlang;

internal sealed record ErlDriverAsyncAccountingControlRequest(
    int Version,
    string Profile,
    ulong Epoch,
    string Generation,
    ulong Token,
    string Action
);
