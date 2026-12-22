internal static class BeamCorpusDiagnostics
{
    internal const string Usage =
        "Usage: Erlang.BeamCorpus <OTP-29.2.1 installation> <report.json> [public-key-asn1-headers [otp-source-headers]] [--modules-file <path>] [--jobs <count>]";
    internal const string GenerateAsn1Usage =
        "       Erlang.BeamCorpus --generate-asn1 <schema> <output-directory> [ber|per|uper|jer] [option ...] [-I directory ...]";
    internal const string GeneratePassSourcesUsage =
        "       Erlang.BeamCorpus --generate-pass-sources <sources.txt> <output-directory> <otp-lib> <compiler-version> [include-directories...]";
    internal const string InvalidPassSourceManifest = "List distinct Erlang source filenames with optional tab-separated macro names in the pass source manifest.";
    internal const string NonEmptyPassDestination = "Use an empty output directory for generated compiler pass sources.";
    internal const string ProgressPathAlreadyExists = "Use a new corpus report path when saving progress.";
    internal const string InvalidModuleSelection =
        "The module selection must contain at least one path and no duplicates.";

    internal const string InvalidRecipe = "Unsupported or cyclic OTP build definition.";

    internal static string DifferentSchema(string expected, string actual) =>
        $"The ASN.1 module {actual} does not match the requested module {expected}.";

    internal static string ModuleSelectionReadFailed(string reason) =>
        $"Could not read module selection: {reason}";

    internal static string UnknownModules(IEnumerable<string> modules) =>
        "The reference installation does not contain: " + string.Join(", ", modules.Order(StringComparer.Ordinal));
}
