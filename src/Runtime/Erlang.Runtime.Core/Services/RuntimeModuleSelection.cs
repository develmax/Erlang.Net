namespace Erlang;

public sealed partial class RuntimeModuleSelection
{
    private readonly byte[] image;

    private RuntimeModuleSelection(
        string module,
        RuntimeModuleBackend backend,
        ReadOnlyMemory<byte> bytes,
        IEnumerable<string> dependencies,
        bool fileIoRequests = false,
        bool formatScan = false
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
        if (backend == RuntimeModuleBackend.Managed
            && !DirectOtpModuleNames.Required(module).All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == EppSourceNames.Module
            && !EppSourceNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == ErlFeatureNames.Module
            && (!ErlFeatureNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal))
                || requested.Contains(ErlFeatureNames.BeamLibrary, StringComparer.Ordinal)
                    != requested.Contains(InterpreterCodeNativeNames.Module, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == ErlScannerNames.Module
            && !ErlScannerNames.Vocabulary.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == CerlClausesNames.Module
            && !CerlClausesNames.Dependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == CerlTreesNames.Module
            && !CerlTreesNames.Dependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == CerlNames.Module
            && !CerlNames.Dependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == SofsNames.Module
            && !requested.Contains(DigraphLibraryNames.Graph, StringComparer.Ordinal))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == DigraphLibraryNames.Graph
            && !DigraphLibraryNames.GraphDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == DigraphLibraryNames.Utilities
            && !DigraphLibraryNames.UtilityDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == CalendarLibraryNames.Module
            && !CalendarLibraryNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == TarLibraryNames.Module
            && !TarLibraryNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == ZipLibraryNames.Module
            && !ZipLibraryNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == RandLibraryNames.Module
            && !RandLibraryNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == CodeLibraryDependencies.Loader
            && !requested.Contains(PrimFileEncodingNames.ModuleName, StringComparer.Ordinal))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == ReNames.Module
            && (!requested.Contains(ErlangModuleNames.Module, StringComparer.Ordinal)
                || !requested.Contains(UnicodeNativeNames.Module, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module is PrimFileEncodingNames.ModuleName or InitializationNames.Module or ZlibNames.Module
            && !requested.Contains(ErlangModuleNames.Module, StringComparer.Ordinal))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == OsNativeNames.Module
            && !LibrarySelectionNames.OsDependencies.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == FilelibLibraryNames.Module
            && !FilelibLibraryNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && module == FilenameLibraryNames.Module
            && !FilenameLibraryNames.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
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
        if (backend == RuntimeModuleBackend.Managed && module == IoModuleNames.Module && !fileIoRequests
            && !IoLibraryDependencies.Required.All(value => requested.Contains(value, StringComparer.Ordinal)))
            throw new ArgumentException(LibrarySelectionNames.Dependency, nameof(dependencies));
        if (backend == RuntimeModuleBackend.Managed && !LocalFileSupport.Dependencies(module).All(
            value => requested.Contains(value, StringComparer.Ordinal)))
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
        if (backend == RuntimeModuleBackend.Managed && !formatScan
            && module is IoLibraryDependencies.Formatter or IoFormatScanNames.Formatter)
            throw new ArgumentException(IoFormatScanNames.Explicit, nameof(module));
        FileIoRequests = fileIoRequests;
        FormatScan = formatScan;
        Backend = backend;
        image = bytes.ToArray();
        Dependencies = Array.AsReadOnly(requested.Where(value => value != module).Order(StringComparer.Ordinal).ToArray());
    }

    public string Module { get; }
    internal bool LocalLogger { get; private init; }
    internal bool InitArguments { get; private init; }
    internal bool LoaderEnvironment { get; private init; }
    internal bool LocalArchiveLoader { get; private init; }
    internal bool DiskLogService { get; private init; }
    internal bool FormatScan { get; }
    internal bool FormatText { get; private init; }
    internal bool FileIoRequests { get; }
    internal bool ArchiveIoRequests { get; private init; }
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

    /// <summary>Select init arguments together with archive_extension/0 and objfile_extension/0.</summary>
    public static RuntimeModuleSelection ManagedLoaderInit() => new(
        InitializationNames.Module,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module]
    )
    { InitArguments = true, LoaderEnvironment = true };

    /// <summary>
    /// Select the local efile loader including ZIP member access. Requires
    /// ManagedLoaderInit, StartLocalFileServer and the local prim_zip provider.
    /// Call erl_prim_loader:start/0 from the process that owns the loader.
    /// The loader reads data and never installs code or opens a network connection.
    /// </summary>
    public static RuntimeModuleSelection ManagedLocalArchiveLoader() => new(
        LocalLoaderNames.Module,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        LocalLoaderNames.Required
    )
    { LocalArchiveLoader = true };

    /// <summary>Select init:get_argument/1 and get_arguments/0 for the embedded launch flags.</summary>
    public static RuntimeModuleSelection ManagedInitArguments() => new(
        InitializationNames.Module,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module]
    )
    { InitArguments = true };

    /// <summary>Use local logger state and handlers for log/2,3,4 and the local configuration subset.</summary>
    public static RuntimeModuleSelection ManagedLocalLogger() => new(
        LoggerLibraryNames.Module,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module]
    )
    { LocalLogger = true };

    /// <summary>Select just io_lib:scan_format/2 and unscan_format/1.</summary>
    public static RuntimeModuleSelection ManagedIoLibScan() => new(
        IoLibraryDependencies.Formatter,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module, IoFormatScanNames.Formatter],
        formatScan: true
    );

    /// <summary>Select just io_lib_format:scan/2 and unscan/1.</summary>
    public static RuntimeModuleSelection ManagedIoLibFormatScan() => new(
        IoFormatScanNames.Formatter,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module, ListModuleNames.Module],
        formatScan: true
    );

    /// <summary>Select io_lib scanning and the bounded iolist formatting operations.</summary>
    public static RuntimeModuleSelection ManagedIoLibText() => new(
        IoLibraryDependencies.Formatter,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module, IoFormatScanNames.Formatter],
        formatScan: true
    )
    { FormatText = true };

    /// <summary>Select io_lib_format scanning and the bounded iolist builder.</summary>
    public static RuntimeModuleSelection ManagedIoLibFormatText() => new(
        IoFormatScanNames.Formatter,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module, ListModuleNames.Module, MapModuleNames.Module, StringFloatNativeNames.Module, UnicodeNativeNames.Module],
        formatScan: true
    )
    { FormatText = true };

    /// <summary>Select the local character and device-options subset of io:request/2 for file devices.</summary>
    public static RuntimeModuleSelection ManagedFileIoRequests() => new(
        IoModuleNames.Module,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module, UnicodeNativeNames.Module, NetKernelNativeNames.Module],
        true
    );

    /// <summary>Local file requests plus io:format/1,2 through the selected group leader.</summary>
    public static RuntimeModuleSelection ManagedArchiveIoRequests() => new(
        IoModuleNames.Module,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ErlangModuleNames.Module, UnicodeNativeNames.Module, NetKernelNativeNames.Module],
        true
    )
    { ArchiveIoRequests = true };

    /// <summary>Select disk_log:chunk, bchunk, chunk_step, chunk_info, ichunk_end and info.</summary>
    public static RuntimeModuleSelection ManagedDiskLogReader() => new(
        DiskLogReadLibraryNames.Log,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        DiskLogReadLibraryNames.ReadDependencies
    );

    /// <summary>Select disk_log_server:get_log_pid/1 for lookup in the local ETS registry.</summary>
    public static RuntimeModuleSelection ManagedDiskLogLookup() => new(
        DiskLogReadLibraryNames.Server,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        DiskLogReadLibraryNames.LookupDependencies
    );

    /// <summary>Select the disk_log client and log process. Local writes require explicit runtime permission.</summary>
    public static RuntimeModuleSelection ManagedDiskLog() => new(
        DiskLogReadLibraryNames.Log,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        DiskLogServiceLibraryNames.LogDependencies
    )
    { DiskLogService = true };

    /// <summary>Select the disk_log_server gen_server, including the registry and pending opens.</summary>
    public static RuntimeModuleSelection ManagedDiskLogServer() => new(
        DiskLogReadLibraryNames.Server,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        DiskLogServiceLibraryNames.ServerDependencies
    )
    { DiskLogService = true };

    /// <summary>
    /// Select the ETS-backed application_controller environment for in-memory application
    /// descriptors. Explicitly start the controller with application_controller:start/1.
    /// This selection does not start application masters or read external configurations.
    /// </summary>
    public static RuntimeModuleSelection ManagedApplicationEnvironment() => new(
        KernelSafeLibraryNames.Controller,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        KernelSafeLibraryNames.ControllerDependencies
    );

    /// <summary>
    /// Select kernel:init(safe) and kernel:stop/1. A supervisor and each enabled
    /// child still require their own providers and explicit startup.
    /// </summary>
    public static RuntimeModuleSelection ManagedKernelSafe() => new(
        KernelSafeLibraryNames.Kernel,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [ApplicationLibraryNames.Module, KernelSafeLibraryNames.Controller]
    );

    public static RuntimeModuleSelection Managed(string module, IEnumerable<string>? dependencies)
        => module is DiskLogReadLibraryNames.Log or DiskLogReadLibraryNames.Server
        ? throw new ArgumentException(DiskLogReadLibraryNames.Explicit, nameof(module))
        : module is KernelSafeLibraryNames.Controller or KernelSafeLibraryNames.Kernel
        ? throw new ArgumentException(KernelSafeLibraryNames.Explicit, nameof(module))
        : new(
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
