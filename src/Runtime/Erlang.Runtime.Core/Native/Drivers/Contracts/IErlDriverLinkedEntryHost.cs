namespace Erlang;

internal interface IErlDriverLinkedEntryHost
{
    // Parent prepends an actual linked-in registry descriptor and returns its
    // own identity. This may be called recursively during another entry.init.
    string Session438 { get; }

    ErlDriverLinkedScope BeginInitialization438(ulong ownerImage);

    void EndInitialization438(ErlDriverLinkedScope scope, bool cleanupSucceeded);

    ulong Register(ErlDriverLinkedEntryRequest entry, ErlDriverLinkedScope scope);

    void Remove(ulong identity, ErlDriverLinkedScope scope);
}
