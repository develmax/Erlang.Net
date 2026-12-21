namespace Erlang;

internal sealed class ErlDriverLinkedInitialization : IDisposable
{
    private ErlDriverLinkedServices? owner;
    private readonly HashSet<ErlDriverLinkedRow> before;
    private bool committed;

    internal ErlDriverLinkedInitialization(ErlDriverLinkedServices owner, IEnumerable<ErlDriverLinkedRow> existing)
    {
        this.owner = owner;
        before = new(existing, ReferenceEqualityComparer.Instance);
    }

    internal void Commit() => committed = true;

    internal void Fail438() => owner?.FailLinkedVisibility438();

    public void Dispose()
    {
        ErlDriverLinkedServices? held = owner;
        if (held is null) return;
        owner = null;
        held.EndInitialization435(before, committed);
    }
}
