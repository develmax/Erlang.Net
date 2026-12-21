namespace Erlang;

internal sealed partial class ModuleLiteralDomain
{
    internal bool HasSourceLease819(ModuleLiteralLease lease)
    {
        lock (gate)
            return !retiring && !lease.IsDisposed && ReferenceEquals(lease.Domain, this) && holders.Contains(lease);
    }
}
