namespace Erlang;

internal sealed partial class NativeResourceTypeTable
{
    // Caller owns actual publication writer and names monitor. No C runs here.
    internal NativeResourceUpgradeSnapshot CreateUpgradeSnapshot544(
        NativeResourceLoadTransaction transaction,
        NifNativeResourceImage image,
        NifResourceImagePin loadingPin
    )
    {
        var types = new List<NativeResourceType>();
        foreach (var type in committed)
            if (type.Module527 == image.Image.Module) types.Add(type);

        return new(
            transaction,
            domain,
            image,
            loadingPin,
            types.ToArray()
        );
    }
}
