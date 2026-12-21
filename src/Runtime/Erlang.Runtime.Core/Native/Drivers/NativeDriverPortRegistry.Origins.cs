namespace Erlang;

internal sealed partial class NativeDriverPortRegistry
{
    internal void RequireNativeOrigin(ErlDriverPortIdentity identity)
    {
        lock (gate)
            if (Find(identity) is not { PhysicallyStopped: false })
                throw new InvalidDataException(DriverParentWireNames.Invalid);
    }

    internal PortTerm OriginIdentity(ErlDriverPortIdentity identity)
    {
        lock (gate)
        {
            RequireNativeOrigin(identity);

            return Find(identity)!.Identity;
        }
    }
}
