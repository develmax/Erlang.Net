namespace Erlang;

// Actual ready frontend pin; unlike a CLR reference this blocks child shutdown.
internal sealed class RuntimeAsyncAccountingFrontendLease : IDisposable
{
    private RuntimeDriverFrontend? owner;
    internal bool Admitted;

    internal RuntimeAsyncAccountingFrontendLease(RuntimeDriverFrontend owner) => this.owner = owner;

    public void Dispose()
    {
        var current = Volatile.Read(ref owner);
        if (current is null) return;
        current.ReleaseAsyncAccounting1170(this, ref owner);
    }
}
