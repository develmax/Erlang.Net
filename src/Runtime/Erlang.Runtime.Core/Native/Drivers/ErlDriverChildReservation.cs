namespace Erlang;

internal sealed record ErlDriverChildReservation(
    ulong Attempt,
    ulong Port,
    ulong Owner,
    byte[] PortIdentityEtf,
    byte[] OwnerIdentityEtf
);
