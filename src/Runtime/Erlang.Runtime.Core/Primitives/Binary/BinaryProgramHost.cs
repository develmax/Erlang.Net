namespace Erlang;

internal sealed class BinaryProgramHost : IDisposable
{
    private BinaryProgramLease? lease;

    internal BinaryProgramHost(BinaryProgramBacking backing) => lease = backing.Retain598(BinaryProgramLeaseKind.Host);

    internal bool Owns598(BinaryProgramBacking backing) => Volatile.Read(ref lease)?.Owns598(backing) == true;

    public void Dispose()
    {
        Interlocked.Exchange(ref lease, null)?.Dispose();
        GC.SuppressFinalize(this);
    }

    ~BinaryProgramHost()
    {
        try
        {
            Dispose();
        }
        catch { /* Runtime owner retains failure evidence. */ }
    }
}
