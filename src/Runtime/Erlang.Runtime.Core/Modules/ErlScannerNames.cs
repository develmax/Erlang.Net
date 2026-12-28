namespace Erlang;

internal static class ErlScannerNames
{
    internal const string Module = "erl_scan";
    internal const string Reserved = "reserved_word";
    internal const string FixedReserved = "f_reserved_word";

    internal static readonly string[] Vocabulary =
    [
        ErlFeatureNames.Module,
        ListModuleNames.Module
    ];

    internal static readonly string[] Metadata =
    [
        .. Vocabulary,
        ErlAnnoNames.Module,
        ErlangModuleNames.Module,
        IoLibraryDependencies.Formatter
    ];
}
