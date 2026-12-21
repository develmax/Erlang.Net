namespace Erlang;

public sealed partial class ProcessRuntime
{
    private HamtIndexOwner? hamtIndex429;
    private bool hamtAdmissionClosed429;

    internal HamtIndexRead AcquireHamtIndex429(MapTerm map)
    {
        HamtIndexOwner owner;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(hamtAdmissionClosed429 || disposed || IsHaltRequested, this);
            owner = hamtIndex429 ??= new(this);
        }

        return owner.Acquire(map);
    }

    internal void RequireHamtNode429(HamtBitmapTerm node)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(hamtAdmissionClosed429 || disposed || IsHaltRequested, this);
            if (hamtIndex429 is null || !ReferenceEquals(hamtIndex429.Domain, node.Domain))
                throw new ArgumentException(HamtIndexNames.Foreign);
        }
    }

    internal HamtNodeRead AcquireHamtNode785(HamtBitmapTerm node)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(hamtAdmissionClosed429 || disposed || IsHaltRequested, this);
            if (hamtIndex429 is null || !ReferenceEquals(hamtIndex429.Domain, node.Domain))
                throw new ArgumentException(HamtIndexNames.Foreign);

            return hamtIndex429.AcquireNode785(node);
        }
    }

    private Task CloseHamtIndex429()
    {
        hamtAdmissionClosed429 = true;

        return hamtIndex429?.Close() ?? Task.CompletedTask;
    }

    private Task DrainHamtIndex429()
    {
        lock (gate) return CloseHamtIndex429();
    }

    private Task HamtProcessRetirement429(ProcessContext context, Task previous)
        => !disposed && !context.Self.Equals(InitializationPid) ? previous : Task.WhenAll(previous, CloseHamtIndex429());
}
