namespace Erlang;

/// <summary>Point-in-time debugger data. No process messages or live mailbox handles escape.</summary>
public sealed record ProcessDebugInfo(
    Pid Pid,
    string? Name,
    string State,
    int QueueLength
);
