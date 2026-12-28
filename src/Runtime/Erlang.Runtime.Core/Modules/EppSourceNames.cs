namespace Erlang;

internal static class EppSourceNames
{
    internal const string Module = "epp";
    internal const string DefaultEncoding = "default_encoding";
    internal const string EncodingText = "encoding_to_string";
    internal const string BinaryEncoding = "read_encoding_from_binary";
    internal const string Normalize = "normalize_typed_record_fields";
    internal const string Restore = "restore_typed_record_fields";

    internal static readonly string[] Required =
    [
        ErlangModuleNames.Module,
        ListModuleNames.Module,
        ProplistModuleNames.Module,
        StringFloatNativeNames.Module,
        UnicodeNativeNames.Module
    ];
}
