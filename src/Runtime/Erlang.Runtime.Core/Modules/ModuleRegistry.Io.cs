namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallManagedUnicodeIoFlag() => InstallPreloaded(registry =>
    {
        if (!NetKernelNative.TryCapture(
            owningRuntime,
            NetKernelNativeNames.Module,
            NetKernelNativeNames.UnicodeIo,
            1,
            out var body
        ))
            throw new InvalidOperationException(LibrarySelectionNames.Primitive);
        registry.RegisterReviewedManagedLibrary789(
            NetKernelNativeNames.Module,
            NetKernelNativeNames.UnicodeIo,
            1,
            body
        );
    });

    internal void InstallManagedIoPrimitive() => InstallManagedIoPrimitive(true);

    internal void InstallManagedIoPrimitive(bool printableRange)
    {
        InstallPreloaded(registry =>
        {
            var key = (IoModuleNames.Module, IoModuleNames.Format, 2);
            if (functions.TryGetValue(key, out ErlangFunction? bootstrap))
            {
                if (!IoFormatRequests.IsBootstrap(bootstrap) || sourceOwners.ContainsKey(key))
                {
                    throw new InvalidOperationException(LibrarySelectionNames.Owner);
                }
                functions.Remove(key);
                runtimeErrorBindings.Remove(key);
                ownedBindings507.Remove(key);
            }
            if (!printableRange) return;
            if (!IoPrintableRangeNative.TryCapture(
                owningRuntime,
                IoPrintableRangeNativeNames.Module,
                IoPrintableRangeNativeNames.Function,
                0,
                out ErlangFunction body
            ))
            {
                throw new InvalidOperationException(LibrarySelectionNames.Primitive);
            }
            registry.RegisterReviewedManagedLibrary789(
                IoPrintableRangeNativeNames.Module,
                IoPrintableRangeNativeNames.Function,
                0,
                body
            );
        });
    }
}
