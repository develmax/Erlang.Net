namespace Erlang;

public sealed partial class RuntimeModuleSelection
{
    internal bool WriteTerms { get; private init; }
    internal bool FormatAtoms { get; private init; }
    internal bool ScanMetadata { get; private init; }

    /// <summary>Enable the six in-memory epp encoding and typed-record operations.</summary>
    public static RuntimeModuleSelection ManagedEppSource() => Managed(EppSourceNames.Module, EppSourceNames.Required);

    /// <summary>
    /// Select erl_features without used/1. Requires init:get_arguments/0 and the io_lib term writer.
    /// </summary>
    public static RuntimeModuleSelection ManagedErlFeatures() => Managed(ErlFeatureNames.Module, ErlFeatureNames.Required);

    /// <summary>
    /// Also expose used/1. Select code and beam_lib separately for access to object-code metadata.
    /// </summary>
    public static RuntimeModuleSelection ManagedErlFeaturesWithInspection()
        => Managed(ErlFeatureNames.Module, ErlFeatureNames.Inspection);

    /// <summary>Select erl_scan:reserved_word/1 and f_reserved_word/1 only.</summary>
    public static RuntimeModuleSelection ManagedErlScanKeywords() => Managed(ErlScannerNames.Module, ErlScannerNames.Vocabulary);

    /// <summary>
    /// Select erl_scan vocabulary, token queries, continuation_location/1 and format_error/1.
    /// </summary>
    public static RuntimeModuleSelection ManagedErlScanMetadata() => new(
        ErlScannerNames.Module,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        ErlScannerNames.Metadata
    )
    { ScanMetadata = true };

    /// <summary>
    /// Select the text formatter with atom rendering delegated to io_lib:write_atom/1
    /// and write_atom_as_latin1/1. This preserves the selected scanner's keywords.
    /// </summary>
    public static RuntimeModuleSelection ManagedIoLibFormatWriter() => new(
        IoFormatScanNames.Formatter,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [
            ErlangModuleNames.Module,
            IoLibraryDependencies.Formatter,
            ListModuleNames.Module,
            MapModuleNames.Module,
            StringFloatNativeNames.Module,
            UnicodeNativeNames.Module
        ],
        formatScan: true
    )
    { FormatText = true, FormatAtoms = true };

    /// <summary>
    /// Select io_lib text formatting, term writing and character-list operations.
    /// Requires ManagedIoLibFormatWriter() or the original io_lib_format and an explicit erl_scan vocabulary.
    /// </summary>
    public static RuntimeModuleSelection ManagedIoLibWriter() => new(
        IoLibraryDependencies.Formatter,
        RuntimeModuleBackend.Managed,
        ReadOnlyMemory<byte>.Empty,
        [
            ErlangModuleNames.Module,
            ErlScannerNames.Module,
            IoFormatScanNames.Formatter,
            ListModuleNames.Module,
            MapModuleNames.Module,
            NativeRecordNames.Module
        ],
        formatScan: true
    )
    { FormatText = true, WriteTerms = true };
}
