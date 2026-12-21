namespace Erlang;

internal sealed class PreparedTermTransfer(ProcessTermBorrow borrow, Term portable) : IDisposable
{
    internal Term Portable { get; } = portable;

    public void Dispose() => borrow.Dispose();
}
