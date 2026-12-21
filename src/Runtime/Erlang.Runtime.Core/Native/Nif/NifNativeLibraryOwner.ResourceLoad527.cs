namespace Erlang;

internal sealed unsafe partial class NifNativeLibraryOwner : INifImageRetirementPreparation
{
    private NativeResourceLoadTransaction? resourceLoad527;

    internal void BeginResourceLoad527(NifImageLoadReservation reservation)
    {
        NifNativeResourceImage provider = NativeResourceImages.Get524(image);
        NativeResourceLoadTransaction transaction = initializationContext.Runtime.NativeResources524
            .ResourceTypes527.BeginLoad527(provider, reservation.ResourceBindingReservation527);
        resourceLoad527 = transaction;
        provider.ResourceLoad527 = transaction;
    }

    internal void EndResourceLoadCallback527() => resourceLoad527?.EndLoading527();

    internal NativeResourceUpgradeCommit PrepareResourceUpgrade544()
        => resourceLoad527!.PrepareUpgradeCommit544();

    internal void RollbackResourceLoad527() => resourceLoad527?.Dispose();

    internal NativeResourcePublication? PrepareResourcePublication527() => resourceLoad527?.PreparePublication527();

    void INifImageRetirementPreparation.BeginRetirement()
        => resourceLoad527?.Table527.RetireImage527(image);
}
