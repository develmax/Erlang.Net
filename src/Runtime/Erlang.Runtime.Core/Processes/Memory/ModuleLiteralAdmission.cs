namespace Erlang;

internal sealed class ModuleLiteralAdmission(Action restore) : IDisposable
{
    private Action? pending = restore;

    public void Dispose() => Interlocked.Exchange(ref pending, null)?.Invoke();
}
