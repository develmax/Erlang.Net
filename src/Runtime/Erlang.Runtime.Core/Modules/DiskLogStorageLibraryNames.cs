namespace Erlang;

internal static class DiskLogStorageLibraryNames
{
    internal const string Module = "disk_log_1";
    internal static readonly string[] Required =
    [
        ErlangModuleNames.Module,
        ErrorLoggerLibraryNames.Module,
        FileNameEncodingNames.Module,
        FilelibLibraryNames.Module,
        IoModuleNames.Module,
        ListModuleNames.Module,
        ZlibNames.Module
    ];
}
