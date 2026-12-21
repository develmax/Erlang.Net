namespace Erlang;

internal sealed record ErlDriverHostLaunchOptions(
    TimeSpan StartupTimeout,
    TimeSpan ShutdownTimeout,
    int MaximumFrameBytes
);
