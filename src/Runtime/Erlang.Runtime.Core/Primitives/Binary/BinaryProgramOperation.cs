namespace Erlang;

internal sealed class BinaryProgramOperation(BinaryProgramOwner owner) : IDisposable
{
    private BinaryProgramOwner? current = owner;

    public void Dispose() => Interlocked.Exchange(ref current, null)?.LeaveBuild598();
}
