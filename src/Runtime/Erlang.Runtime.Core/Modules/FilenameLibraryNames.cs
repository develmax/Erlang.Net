namespace Erlang;

internal static class FilenameLibraryNames
{
    internal const string Module = "filename";
    internal static readonly string[] Required =
    [
        BinaryModuleNames.Module,
        ErlangModuleNames.Module,
        FileNameEncodingNames.Module,
        InitializationNames.Module,
        ListModuleNames.Module,
        OsNativeNames.Module,
        StringFloatNativeNames.Module,
        UnicodeNativeNames.Module
    ];
}
