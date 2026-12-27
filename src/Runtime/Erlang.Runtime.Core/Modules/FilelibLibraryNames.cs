namespace Erlang;

internal static class FilelibLibraryNames
{
    internal const string Module = "filelib";
    internal static readonly string[] Required =
    [
        ApplicationLibraryNames.Module,
        CodeLibraryDependencies.Loader,
        ErlangModuleNames.Module,
        FileNameEncodingNames.Module,
        FilenameLibraryNames.Module,
        GbSetsNames.Module,
        ListModuleNames.Module,
        OrdsetCoreNames.Module,
        OsNativeNames.Module,
        ReNames.Module,
        SetsNames.Module
    ];
}
