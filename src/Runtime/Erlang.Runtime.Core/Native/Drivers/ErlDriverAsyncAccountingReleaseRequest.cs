namespace Erlang;

internal sealed record ErlDriverAsyncAccountingReleaseRequest(
    int Version,
    string Profile,
    ulong Epoch,
    string Generation,
    ulong Token
);
