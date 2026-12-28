namespace Erlang;

internal static class DiskLogReadLibraryNames
{
    internal const string Reader = "wrap_log_reader";
    internal const string Log = "disk_log";
    internal const string Server = "disk_log_server";
    internal const string Explicit = "Select ManagedDiskLog and ManagedDiskLogServer for the service, or ManagedDiskLogReader and ManagedDiskLogLookup for reading";
    internal static readonly string[] LookupDependencies = [RuntimeEtsFacetNames.Module];
    internal static readonly string[] ReadDependencies = [Server, ErlangModuleNames.Module, ListModuleNames.Module];
    internal static readonly string[] ReaderDependencies =
    [
        Log,
        CalendarLibraryNames.Module,
        DiskLogStorageLibraryNames.Module,
        ErlangModuleNames.Module,
        FileNameEncodingNames.Module,
        ListModuleNames.Module
    ];
}
