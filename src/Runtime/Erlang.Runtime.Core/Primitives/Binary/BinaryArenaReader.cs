namespace Erlang;

internal sealed class BinaryArenaReader(BinaryProgramBacking owner) : IDisposable
{
    private BinaryProgramBacking? backing = owner;

    internal void Require598(BinaryProgramArena arena)
    {
        BinaryProgramBacking current = Volatile.Read(ref backing) ?? throw new ObjectDisposedException(nameof(BinaryArenaReader));
        if (!ReferenceEquals(current.Arena598, arena)) throw new InvalidOperationException(BinaryArenaNames.Invalid);
    }

    public void Dispose() => Interlocked.Exchange(ref backing, null)?.ReleaseReader598();
}
