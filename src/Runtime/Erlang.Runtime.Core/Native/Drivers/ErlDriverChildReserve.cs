namespace Erlang;

internal sealed record ErlDriverChildReserve(ulong Attempt, ulong Owner, byte[] Name);
