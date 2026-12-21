namespace Erlang;

internal sealed record ErlDriverLinkedEntryRequest(ulong OwnerImage, byte[] Name, uint Flags);
