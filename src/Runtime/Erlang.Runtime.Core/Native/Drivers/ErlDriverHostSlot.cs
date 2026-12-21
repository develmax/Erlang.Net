namespace Erlang;

internal sealed class ErlDriverHostSlot
{
    internal ErlDriverHostSlot(
        ulong identity,
        ErlDriverImage image,
        ErlDriverEntry entry,
        object driverGate
    )
    {
        Identity = identity;
        Image = image;
        Entry = entry;
        DriverGate = driverGate;
    }

    internal ulong Identity { get; }
    internal ErlDriverImage Image { get; }
    internal ErlDriverEntry Entry { get; }
    internal object DriverGate { get; }
}
