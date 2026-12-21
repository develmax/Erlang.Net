namespace Erlang;

internal sealed class ProcessBinaryFrame(ProcessBinaryRegistry registry, object owner) : IDisposable
{
    private readonly Dictionary<int, ProcessBinaryLease> roots = new();
    private bool disposed;

    internal ProcessBinaryPublication Prepare512(int slot, Term value)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ProcessBinaryLease next = registry.Retain512(owner, value);
        try
        {
            roots.TryGetValue(slot, out ProcessBinaryLease? previous);
            var publication = new ProcessBinaryPublication(
                this,
                slot,
                previous,
                next
            );
            roots[slot] = next;

            return publication;
        }
        catch
        {
            next.Dispose();
            throw;
        }
    }

    internal void Rollback512(int slot, ProcessBinaryLease? previous)
    {
        if (previous is null)
            roots.Remove(slot);
        else
            roots[slot] = previous;
    }

    internal void Clear512(int slot)
    {
        if (roots.Remove(slot, out ProcessBinaryLease? previous))
            previous.Dispose();
    }

    internal void ClearAll512()
    {
        foreach (ProcessBinaryLease lease in roots.Values)
            lease.Dispose();
        roots.Clear();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        ClearAll512();
        registry.Leave512(owner);
    }
}
