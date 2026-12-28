namespace Erlang;

internal static class ErlFeatureNames
{
    internal const string Module = "erl_features";
    internal const string BeamLibrary = "beam_lib";
    internal const string All = "all";
    internal const string Configurable = "configurable";
    internal const string Info = "info";
    internal const string Short = "short";
    internal const string Long = "long";
    internal const string Enabled = "enabled";
    internal const string Keywords = "keywords";
    internal const string InitializeParse = "init_parse_state";
    internal const string UpdateParse = "update_parse_state";
    internal const string KeywordFunction = "keyword_fun";
    internal const string Used = "used";
    internal const string FormatError = "format_error";

    internal static readonly string[] Required =
    [
        ErlangModuleNames.Module,
        InitializationNames.Module,
        IoLibraryDependencies.Formatter,
        ListModuleNames.Module,
        MapModuleNames.Module,
        OsNativeNames.Module,
        PersistentTermNativeNames.Module,
        ProplistModuleNames.Module,
        StringFloatNativeNames.Module
    ];

    internal static readonly string[] Inspection = [.. Required, BeamLibrary, InterpreterCodeNativeNames.Module];
}
