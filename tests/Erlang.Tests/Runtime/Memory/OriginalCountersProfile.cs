namespace Erlang.Tests;

internal sealed record OriginalCountersProfile(
    int WordSize,
    int Schedulers,
    int Online,
    bool DebugCompiled
);
