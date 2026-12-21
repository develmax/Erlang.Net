namespace Erlang;

internal sealed record ErlDriverMonitorRequest(ulong Attempt, ulong TargetActor, byte[] TargetIdentityEtf);
