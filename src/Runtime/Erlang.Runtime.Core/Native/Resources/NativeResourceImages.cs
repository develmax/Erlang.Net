using System.Runtime.CompilerServices;

namespace Erlang;

internal static class NativeResourceImages
{
    private static readonly object Gate = new();
    private static readonly ConditionalWeakTable<ModuleCodeImage, NifNativeResourceImage> Images = new();

    internal static void Register524(NifNativeResourceImage image)
    {
        lock (Gate)
        {
            if (Images.TryGetValue(image.Image, out NifNativeResourceImage? old))
            {
                if (!old.IsDisposed524)
                    throw new InvalidOperationException(NativeResourceLifetimeNames.ImageUnavailable);
                Images.Remove(image.Image);
            }
            Images.Add(image.Image, image);
        }
    }

    internal static bool TryGet527(ModuleCodeImage image, out NifNativeResourceImage? result)
    {
        lock (Gate) return Images.TryGetValue(image, out result);
    }

    internal static NifNativeResourceImage Get524(ModuleCodeImage image)
    {
        lock (Gate)
            return Images.TryGetValue(image, out NifNativeResourceImage? result) ? result
                : throw new InvalidOperationException(NativeResourceLifetimeNames.ImageUnavailable);
    }
}
