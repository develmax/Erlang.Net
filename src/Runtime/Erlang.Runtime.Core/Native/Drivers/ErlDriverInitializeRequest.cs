namespace Erlang;

internal sealed record ErlDriverInitializeRequest(ErlDriverSystemInfo SystemInfo, string StartupDirectory);
