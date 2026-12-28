namespace Erlang;

internal static class ZipLibraryNames
{
    internal const string Module = "zip";
    internal static readonly string[] Required =
    [
        CalendarLibraryNames.Module,
        ErlangModuleNames.Module,
        ErrorLoggerLibraryNames.Module,
        FileNameEncodingNames.Module,
        FilelibLibraryNames.Module,
        FilenameLibraryNames.Module,
        IoModuleNames.Module,
        ListModuleNames.Module,
        OsNativeNames.Module,
        ProplistModuleNames.Module,
        StringFloatNativeNames.Module,
        UnicodeNativeNames.Module,
        ZlibNames.Module
    ];
}
