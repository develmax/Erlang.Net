namespace Erlang;

internal sealed record ErlDriverAsyncAccountingCaptureReply(
    int Version,
    string Profile,
    ulong Epoch,
    string Generation,
    ulong Token,
    uint Count,
    ulong Frequency,
    ulong RawQpcFrequency
);
