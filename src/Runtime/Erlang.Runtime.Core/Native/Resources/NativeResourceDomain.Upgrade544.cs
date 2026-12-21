namespace Erlang;

internal sealed partial class NativeResourceDomain
{
    internal void RequireUpgradeAdmission544()
    {
        lock (gate)
            ObjectDisposedException.ThrowIf(closing, NativeResourceLifetimeNames.Closed);
    }

    internal NativeResourceType CreateUpgradePendingType544(
        string name,
        NifNativeResourceImage image,
        NativeResourceLoadTransaction transaction,
        NativeResourceUpgradeSnapshot snapshot
    )
    {
        lock (gate)
        {
            // Closing is permitted only for this exact active admitted load.
            if (pendingLoads527 == 0 || !snapshot.IsActiveFor544(transaction, this, image))
                throw new InvalidOperationException(NativeResourceUpgradeSnapshotNames.Authority);
            var type = new NativeResourceType(
                name,
                image,
                0,
                0,
                0,
                0
            );
            try
            {
                types.Add(type);
            }
            catch
            {
                type.Dispose();
                throw;
            }

            return type;
        }
    }
}
