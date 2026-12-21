namespace Erlang;

internal sealed record ErlDriverAsyncAccountingAck(
    int Version,
    string Profile,
    ulong Epoch,
    string Generation,
    ulong Token,
    string Phase
);
