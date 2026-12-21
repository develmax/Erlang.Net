namespace Erlang;

internal sealed class ProcessBinaryPublication(
    ProcessBinaryFrame frame,
    int slot,
    ProcessBinaryLease? previous,
    ProcessBinaryLease next
) : IDisposable
{
    private bool completed;

    internal void Commit512()
    {
        if (completed)
            throw new InvalidOperationException(BinaryPayloadNames.PublicationClosed);
        completed = true;
        previous?.Dispose();
    }

    public void Dispose()
    {
        if (completed)
            return;
        completed = true;
        frame.Rollback512(slot, previous);
        next.Dispose();
    }
}
