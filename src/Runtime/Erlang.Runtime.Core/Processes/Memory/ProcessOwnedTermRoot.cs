namespace Erlang;

internal sealed class ProcessOwnedTermRoot(
    ProcessOwnedTermHeap owner,
    long lease,
    ProcessOwnedTermId id
) : IDisposable
{
    internal ProcessOwnedTermHeap Owner { get; } = owner;
    internal long Lease { get; } = lease;
    internal ProcessOwnedTermId Id { get; } = id;

    internal byte[] ReadBinary() => Owner.ReadBinary(this);

    internal ProcessOwnedTermId[] ReadReferences() => Owner.ReadReferences(this);

    internal void WriteReference(int index, ProcessOwnedTermId value) => Owner.WriteReference(this, index, value);

    public void Dispose() => Owner.Release(this);
}
