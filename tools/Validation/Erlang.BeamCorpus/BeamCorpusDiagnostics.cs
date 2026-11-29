internal static class BeamCorpusDiagnostics
{
    internal const string Usage =
        "Usage: Erlang.BeamCorpus <OTP-29.1.1 installation> <report.json> [public-key-asn1-headers [otp-source-headers]] [--modules-file <path>] [--jobs <count>] [--pass-provider <managed-assembly>]";
    internal const string GenerateAsn1Usage =
        "       Erlang.BeamCorpus --generate-asn1 <schema.asn1> <output-directory>";
    internal const string GeneratePassSourcesUsage =
        "       Erlang.BeamCorpus --generate-pass-sources <sources.txt> <output-directory> <otp-lib> <compiler-version> [include-directories...]";
    internal const string InvalidPassSourceManifest = "List distinct Erlang source filenames with optional tab-separated macro names in the pass source manifest.";
    internal const string NonEmptyPassDestination = "Use an empty output directory for generated compiler pass sources.";
    internal const string ProgressPathAlreadyExists = "Use a new corpus report path when saving progress.";
    internal const string InvalidPassProvider = "The managed compiler pass provider does not exist or contains no generated modules.";
    internal const string InvalidModuleSelection =
        "The module selection must contain at least one path and no duplicates.";

    internal static string ModuleSelectionReadFailed(string reason) =>
        $"Could not read module selection: {reason}";

    internal static string UnknownModules(IEnumerable<string> modules) =>
        "The reference installation does not contain: " + string.Join(", ", modules.Order(StringComparer.Ordinal));
}
