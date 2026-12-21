namespace Erlang;

internal sealed class ManagedCollectorSlot
{
    internal object? Reservation;
    internal ProcessContext? Actor;
    internal PreparedBeamImage? Source;

    internal void Clear()
    {
        Reservation = null;
        Actor = null;
        Source = null;
    }
}
