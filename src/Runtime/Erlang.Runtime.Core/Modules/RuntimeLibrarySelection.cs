namespace Erlang;

public sealed class RuntimeLibrarySelection
{
    public RuntimeLibrarySelection(IEnumerable<RuntimeModuleSelection> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        RuntimeModuleSelection[] owned = modules.ToArray();
        foreach (RuntimeModuleSelection module in owned)
            ArgumentNullException.ThrowIfNull(module);
        if (owned.Select(value => value.Module).Distinct(StringComparer.Ordinal).Count() != owned.Length)
            throw new ArgumentException(LibrarySelectionNames.Request, nameof(modules));
        var selected = owned.Select(value => value.Module).ToHashSet(StringComparer.Ordinal);
        foreach (RuntimeModuleSelection module in owned)
            foreach (string dependency in module.Dependencies)
                if (!selected.Contains(dependency))
                    throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        if (owned.Any(item => item.BootFile is not null) && !owned.Any(item => item.BootFiles))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        if (owned.Any(item => item.Module == KernelSafeLibraryNames.Controller && item.Backend == RuntimeModuleBackend.Managed)
            && owned.Any(item => item.Backend == RuntimeModuleBackend.Managed
                && (item.Module == InitializationNames.Module && !item.InitArguments
                    || item.Module == IoLibraryDependencies.Formatter && !item.FormatText)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        if (owned.Any(item => item.DiskLogService)
            && owned.Any(item => item.Module is DiskLogReadLibraryNames.Log or DiskLogReadLibraryNames.Server
                && item.Backend == RuntimeModuleBackend.Managed && !item.DiskLogService))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        if (owned.Any(item => item.WriteTerms)
            && owned.Any(item => item.Module == IoFormatScanNames.Formatter && item.Backend == RuntimeModuleBackend.Managed
                && !item.FormatAtoms))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        if (owned.Any(item => item.ScanMetadata || item.FormatAtoms)
            && owned.Any(item => item.Module == IoLibraryDependencies.Formatter && item.Backend == RuntimeModuleBackend.Managed
                && !item.WriteTerms))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        if (owned.Any(item => item.Module == ErlFeatureNames.Module && item.Backend == RuntimeModuleBackend.Managed)
            && owned.Any(item => item.Backend == RuntimeModuleBackend.Managed
                && (item.Module == InitializationNames.Module && !item.InitArguments
                    || item.Module == IoLibraryDependencies.Formatter && !item.WriteTerms)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        if (owned.Any(item => item.Module == IoLibraryDependencies.Formatter && item.FormatText)
            && owned.Any(item => item.Module == IoFormatScanNames.Formatter && item.FormatScan && !item.FormatText))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        if (owned.Any(item => item.Module is ZipLibraryNames.Module or TarLibraryNames.Module
            or DiskLogStorageLibraryNames.Module
            && item.Backend == RuntimeModuleBackend.Managed)
            && owned.Any(item => item.FileIoRequests && !item.ArchiveIoRequests))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(modules));
        Modules = Array.AsReadOnly(owned.OrderBy(value => value.Module, StringComparer.Ordinal).ToArray());
    }

    public IReadOnlyList<RuntimeModuleSelection> Modules { get; }

    /// <summary>True for selections loaded by RuntimeLibraryManifest.LoadManagedOnly.</summary>
    public bool RequiresManagedOnly { get; internal init; }
}
