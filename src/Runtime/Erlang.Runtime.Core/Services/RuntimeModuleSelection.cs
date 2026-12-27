namespace Erlang;

public sealed class RuntimeModuleSelection
{
    private readonly byte[] image;

    private RuntimeModuleSelection(
        string module,
        RuntimeModuleBackend backend,
        ReadOnlyMemory<byte> bytes,
        IEnumerable<string> dependencies
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(module);
        ArgumentNullException.ThrowIfNull(dependencies);
        if (backend == RuntimeModuleBackend.Managed && !LibrarySelectionNames.ManagedModules.Contains(module, StringComparer.Ordinal))
            throw new ArgumentException(LibrarySelectionNames.BeamOnly, nameof(module));
        string[] requested = dependencies.ToArray();
        foreach (string dependency in requested)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(dependency);
        }
        if (requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
            throw new ArgumentException(LibrarySelectionNames.Request, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == DigraphLibraryNames.Graph
            && !DigraphLibraryNames.GraphDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == DigraphLibraryNames.Utilities
            && !DigraphLibraryNames.UtilityDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == CalendarLibraryNames.Module
            && !CalendarLibraryNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == StringFloatNativeNames.Module
            && !LibrarySelectionNames.StringDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == ErlCommentScan.Module
            && !requested.Contains(StringFloatNativeNames.Module, StringComparer.Ordinal))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == SchedulerLibraryNames.Module
            && !requested.Contains(ListModuleNames.Module, StringComparer.Ordinal))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == UnicodeNativeNames.Module
            && !LibrarySelectionNames.UnicodeDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == DetsLibraryModuleNames.Module
            && !LibrarySelectionNames.DetsDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == IoModuleNames.Module
            && !IoLibraryDependencies.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == ErtsInternalProtocol.KernelRefc
            && !LibrarySelectionNames.KernelRefcDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Beam && bytes.IsEmpty)
            throw new ArgumentException(LibrarySelectionNames.Request, nameof(bytes));
        if (backend == RuntimeModuleBackend.Managed && module == InterpreterCodeNativeNames.Module
            && !LibrarySelectionNames.CodeDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        Module = module;
        Backend = backend;
        image = bytes.ToArray();
        Dependencies = Array.AsReadOnly(requested.Where(value => value != module).Order(StringComparer.Ordinal).ToArray());
    }

    public string Module { get; }
    public RuntimeModuleBackend Backend { get; }
    public IReadOnlyList<string> Dependencies { get; }
    internal ReadOnlyMemory<byte> OwnedImage => image;
    internal object? ClrOwner { get; private init; }
    internal IReadOnlySet<(string, int)>? ClrExports { get; private init; }
    internal Action<ModuleRegistry, IReadOnlyDictionary<(string, int), ErlangFunction>>? PublishClr { get; private init; }

    internal static RuntimeModuleSelection Clr(
        string module,
        IEnumerable<string> dependencies,
        object owner,
        IEnumerable<(string, int)> exports,
        Action<ModuleRegistry, IReadOnlyDictionary<(string, int), ErlangFunction>> publish
    ) => new(
        module,
        RuntimeModuleBackend.Clr,
        ReadOnlyMemory<byte>.Empty,
        dependencies
    )
    {
        ClrOwner = owner,
        ClrExports = exports.ToHashSet(),
        PublishClr = publish
    };

    internal bool RegistryImports { get; private init; }

    /// <summary>
    /// Trusted BEAM only. Resolve imports outside the explicitly selected set through
    /// the runtime registry at call time. Missing targets raise undef.
    /// </summary>
    public static RuntimeModuleSelection BeamWithRegistryImports(
        string module,
        ReadOnlyMemory<byte> image,
        IEnumerable<string> dependencies
    ) => new(
        module,
        RuntimeModuleBackend.Beam,
        image,
        dependencies
    )
    { RegistryImports = true };

    public static RuntimeModuleSelection Managed(string module)
        => Managed(module, null);

    public static RuntimeModuleSelection Managed(string module, IEnumerable<string>? dependencies)
        => new(
            module,
            RuntimeModuleBackend.Managed,
            ReadOnlyMemory<byte>.Empty,
            dependencies ?? Array.Empty<string>()
        );

    public static RuntimeModuleSelection Beam(
        string module,
        ReadOnlyMemory<byte> image,
        IEnumerable<string>? dependencies = null
    ) => new(
        module,
        RuntimeModuleBackend.Beam,
        image,
        dependencies ?? Array.Empty<string>()
    );
}
