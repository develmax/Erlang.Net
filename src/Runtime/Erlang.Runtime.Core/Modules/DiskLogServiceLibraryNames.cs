namespace Erlang;

internal static class DiskLogServiceLibraryNames
{
    internal const string Supervisor = DirectOtpModuleNames.Name_disk_log_sup;
    internal static readonly string[] LogDependencies =
    [
        .. DiskLogReadLibraryNames.ReadDependencies,
        ProcLibLibraryNames.Module,
        RuntimeEtsFacetNames.Module,
        SysLibraryNames.Module,
        DiskLogStorageLibraryNames.Module,
        IoLibraryDependencies.Formatter,
        PosixMessageNames.Module,
        FileNameEncodingNames.Module
    ];
    internal static readonly string[] ServerDependencies =
    [
        .. DiskLogReadLibraryNames.LookupDependencies,
        GenServerLibraryNames.Module,
        DiskLogReadLibraryNames.Log,
        ErlangModuleNames.Module,
        ListModuleNames.Module,
        SupervisorLibraryNames.Module,
        Supervisor
    ];
}
