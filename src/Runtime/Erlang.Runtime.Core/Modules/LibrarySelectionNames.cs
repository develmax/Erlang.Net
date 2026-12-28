namespace Erlang;

internal static class LibrarySelectionNames
{
    internal const string UnicodeUtilityModule = "unicode_util";

    internal static readonly string[] ManagedModules =
    [
        .. DirectOtpModuleNames.All,
        ErlAnnoNames.Module,
        EppSourceNames.Module,
        ErlFeatureNames.Module,
        ErlScannerNames.Module,
        PosixMessageNames.Module,
        OtpInternalNames.Module,
        ErlInternalNames.Module,
        CalendarLibraryNames.Module,
        RandLibraryNames.Module,
        ArrayNames.Module,
        DigraphLibraryNames.Graph,
        DigraphLibraryNames.Utilities,
        SofsNames.Module,
        CerlNames.Module,
        CerlTreesNames.Module,
        CerlClausesNames.Module,
        Base64Names.Module,
        OrddictNames.Module,
        GbSetsNames.Module,
        GbTreesNames.Module,
        DictNames.Module,
        SetsNames.Module,
        NativeRecordNames.Module,
        PersistentTermNativeNames.Module,
        ErlCommentScan.Module,
        ErrorLoggerLibraryNames.Module,
        LoggerLibraryNames.Module,
        IoLibraryDependencies.Formatter,
        IoFormatScanNames.Formatter,
        ErlangModuleNames.Module,
        ErpcLibraryModuleNames.Module,
        RpcLibraryModuleNames.Module,
        NetKernelNativeNames.Module,
        ErtsInternalContract.Module,
        InterpreterCodeNativeNames.Module,
        ListModuleNames.Module,
        QueueModuleNames.Module,
        ProplistModuleNames.Module,
        OrdsetCoreNames.Module,
        MapModuleNames.Module,
        BinaryModuleNames.Module,
        MathNativeNames.Module,
        StringFloatNativeNames.Module,
        UnicodeNativeNames.Module,
        IoModuleNames.Module,
        FileNameEncodingNames.Module,
        FilenameLibraryNames.Module,
        FilelibLibraryNames.Module,
        OsNativeNames.Module,
        PrimFileEncodingNames.ModuleName,
        LocalFileNames.Buffer,
        LocalFileNames.Raw,
        LocalFileNames.List,
        LocalFileNames.Ram,
        DiskLogStorageLibraryNames.Module,
        DiskLogReadLibraryNames.Reader,
        DiskLogReadLibraryNames.Log,
        DiskLogReadLibraryNames.Server,
        LocalFileNames.Delayed,
        LocalFileNames.Compressed,
        LocalFileNames.Deflate,
        LocalFileNames.Inflate,
        LocalFileNames.Server,
        CodeLibraryDependencies.Loader,
        ReNames.Module,
        ZlibNames.Module,
        PrimZipNames.Module,
        ZipLibraryNames.Module,
        TarLibraryNames.Module,
        InitializationNames.Module,
        GenEventLibraryModuleNames.Module,
        GenStatemLibraryNames.Module,
        SupervisorLibraryNames.Module,
        TimerLibraryModuleNames.Module,
        LibrarySelectionNames.UnicodeUtilityModule,
        RuntimeEtsFacetNames.Module,
        DetsLibraryModuleNames.Module,
        GenLibraryNames.Module,
        ProcLibLibraryNames.Module,
        GenServerLibraryNames.Module,
        SysLibraryNames.Module,
        ApplicationLibraryNames.Module,
        KernelSafeLibraryNames.Controller,
        KernelSafeLibraryNames.Kernel,
        ErtsInternalProtocol.KernelRefc,
        SequenceTraceNames.Module,
        SchedulerLibraryNames.Module,
        ErlTracerModule.Name
    ];
    internal static readonly string[] OsDependencies =
    [
        ApplicationLibraryNames.Module,
        BinaryModuleNames.Module,
        ErlangModuleNames.Module,
        FileNameEncodingNames.Module,
        FilenameLibraryNames.Module,
        ListModuleNames.Module,
        PersistentTermNativeNames.Module,
        StringFloatNativeNames.Module,
        UnicodeNativeNames.Module
    ];
    internal static readonly string[] KernelRefcDependencies = [ErtsInternalContract.Module, GenServerLibraryNames.Module, MapModuleNames.Module];
    internal static readonly string[] StringDependencies = [ListModuleNames.Module, UnicodeNativeNames.Module, LibrarySelectionNames.UnicodeUtilityModule];
    internal static readonly string[] UnicodeDependencies = [ListModuleNames.Module, LibrarySelectionNames.UnicodeUtilityModule];
    internal static readonly string[] DetsDependencies = DetsLibraryModuleNames.Required;
    internal static readonly string[] CodeDependencies = CodeLibraryDependencies.Required;
    internal const string Request = "Invalid startup library selection";
    internal const string BeamOnly = "Selected library requires the original BEAM backend";
    internal const string Phase = "Startup library selection failed";
    internal const string Cleanup = "Startup selection and owned runtime cleanup failed";
    internal const string Primitive = "Required native primitive is unavailable";
    internal const string MissingExport = "Selected BEAM image omits a managed library export";
    internal const string Dependency = "Pure dependency must be explicitly selected with the required MFA";
    internal const string Owner = "Selected library ownership changed during startup";
    internal const string Publish = "Atomic library publication was refused";
    internal const string Purge = "Bootstrap library old code was not purged";
    internal const string Worker = "Startup worker exited without a successful result";
    internal const string OnLoadOrder = "Explicit startup on_load order must contain every selected callback exactly once";
    internal const string OnLoadFailed = "Startup on_load callback did not publish its original image";
    internal const string ContextSeparator = ": ";
    internal const string DependencyArrow = " -> ";
    internal const string FunctionSeparator = ":";
    internal const string AritySeparator = "/";
}
