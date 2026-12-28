namespace Erlang;

public sealed class RuntimeLibraryStartupOptions
{
    /// <summary>Require managed startup and enforce the same restriction for the VM lifetime.</summary>
    public bool ManagedOnly { get; init; }

    public RuntimeTimeWarpMode TimeWarpMode { get; init; } = RuntimeTimeWarpMode.MultiTimeWarp;

    /// <summary>Physical dirty CPU workers, initially online. Must fit the normal scheduler capacity.</summary>
    public int DirtyCpuSchedulerCount { get; init; } = DirtyNativePoolParameters.DefaultCpuWorkers;

    public int DirtyIoSchedulerCount { get; init; } = DirtyNativePoolParameters.DefaultIoWorkers;

    /// <summary>Start a local file_server_2 for file:get_cwd/0,1. Other file requests return enotsup.</summary>
    public bool StartWorkingDirectoryServer { get; init; }

    /// <summary>Start file_server_2 for cwd and file/link metadata through the selected prim_file module.</summary>
    public bool StartFileMetadataServer { get; init; }

    /// <summary>Start file_server_2 for cwd, metadata, directory listings and link targets.</summary>
    public bool StartDirectoryServer { get; init; }

    /// <summary>Additionally allow make_dir/1 for the explicitly selected directory server and managed prim_file.</summary>
    public bool AllowDirectoryCreation { get; init; }

    /// <summary>Start a local file_server_2 with host file reads and explicitly selected descriptor modules.</summary>
    public bool StartLocalFileServer { get; init; }

    /// <summary>
    /// Give the managed local file server and raw descriptors a per-runtime working
    /// directory. Relative paths use that directory without changing the host process.
    /// Requires StartLocalFileServer. This grants no additional write permissions.
    /// </summary>
    public bool AllowWorkingDirectoryChanges { get; init; }

    /// <summary>Additionally allow local writes, deletion, rename and empty-directory removal. This is not a sandbox.</summary>
    public bool AllowLocalFileWrites { get; init; }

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
