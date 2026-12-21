namespace Erlang;

// Session-local tombstones make reserve/commit/abort idempotent. Data pointers
// never cross this parent-side transaction or the wire.
internal sealed class ErlDriverChildAttempt(ErlDriverChildReserve request, ErlDriverChildReservation reservation, NativeDriverPortRow row)
{
    internal ErlDriverChildReserve Request { get; } = request;
    internal ErlDriverChildReservation Reservation { get; } = reservation;
    internal NativeDriverPortRow? Row { get; set; } = row;
    internal bool Committed;
    internal bool Aborted;
}
