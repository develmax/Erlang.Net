namespace Erlang;

internal sealed class PreparedHamtBitmapUse(PreparedHamtBitmap owner) : IDisposable
{
    private PreparedHamtBitmap? current = owner;

    internal bool IsFor(PreparedHamtBitmap owner) => ReferenceEquals(Volatile.Read(ref current), owner);

    public void Dispose() => Interlocked.Exchange(ref current, null)?.Leave();
}
