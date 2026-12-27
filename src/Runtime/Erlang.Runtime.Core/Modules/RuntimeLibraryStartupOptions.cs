namespace Erlang;

public sealed class RuntimeLibraryStartupOptions
{
    /// <summary>Require managed startup and enforce the same restriction for the VM lifetime.</summary>
    public bool ManagedOnly { get; init; }

    public RuntimeTimeWarpMode TimeWarpMode { get; init; } = RuntimeTimeWarpMode.MultiTimeWarp;

    /// <summary>Physical dirty CPU workers, initially online. Must fit the normal scheduler capacity.</summary>
    public int DirtyCpuSchedulerCount { get; init; } = DirtyNativePoolParameters.DefaultCpuWorkers;

    public int DirtyIoSchedulerCount { get; init; } = DirtyNativePoolParameters.DefaultIoWorkers;

    public RuntimeLibraryStartupOptions(
        RuntimeNativePrimitives nativePrimitives = RuntimeNativePrimitives.None,
        bool bootstrapFileSystem = false,
        IEnumerable<string>? onLoadOrder = null
    )
    {
        RuntimeNativePrimitiveProviders.Validate(nativePrimitives);
        string[] order = onLoadOrder?.ToArray() ?? Array.Empty<string>();
        foreach (string module in order)
            ArgumentException.ThrowIfNullOrWhiteSpace(module);
        if (order.Distinct(StringComparer.Ordinal).Count() != order.Length)
            throw new ArgumentException(LibrarySelectionNames.OnLoadOrder, nameof(onLoadOrder));
        NativePrimitives = nativePrimitives;
        BootstrapFileSystem = bootstrapFileSystem;
        OnLoadOrder = Array.AsReadOnly(order);
    }

    public RuntimeLibraryStartupOptions(
        RuntimeNativePrimitives nativePrimitives,
        bool bootstrapFileSystem,
        IEnumerable<string>? onLoadOrder,
        RuntimeDriverFrontendOptions driverFrontend
    ) : this(nativePrimitives, bootstrapFileSystem, onLoadOrder)
    {
        ArgumentNullException.ThrowIfNull(driverFrontend);
        DriverFrontend = driverFrontend;
    }

    public RuntimeDriverFrontendOptions? DriverFrontend { get; }

    public RuntimeNativePrimitives NativePrimitives { get; }
    public bool BootstrapFileSystem { get; }
    public IReadOnlyList<string> OnLoadOrder { get; }
}
