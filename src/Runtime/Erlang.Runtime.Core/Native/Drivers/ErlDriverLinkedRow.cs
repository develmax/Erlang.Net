namespace Erlang;

internal sealed class ErlDriverLinkedRow
{
    internal ErlDriverLinkedRow(ErlDriverImage image, ErlDriverEntry entry, ErlDriverImageLease lease)
    {
        Image = image;
        Entry = entry;
        Lease = lease;
    }

    internal ErlDriverImage Image { get; }
    internal ErlDriverEntry Entry { get; }
    internal ErlDriverImageLease Lease { get; }
    internal object DriverGate { get; } = new();
    internal ulong Identity { get; set; }
}
