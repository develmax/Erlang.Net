namespace Erlang;

internal static class TarLibraryNames
{
    internal const string Module = "erl_tar";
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
        LocalFileNames.Compressed,
        LocalFileNames.Ram,
        OrdsetCoreNames.Module,
        OsNativeNames.Module,
        UnicodeNativeNames.Module,
        ZlibNames.Module
    ];
}
