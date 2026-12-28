internal static class DirectOtpDiagnostics
{
    internal static string CallMismatch(string module, IEnumerable<string> missing, IEnumerable<string> extra)
        => "OTP import mismatch for " + module + ". Unaccounted imports [" + string.Join(", ", missing.Order(StringComparer.Ordinal))
            + "]. Unpinned calls [" + string.Join(", ", extra.Order(StringComparer.Ordinal)) + "].";

    internal const string Usage = "Expected --inspect-direct-otp ROOT PLAN, --direct-otp ROOT NEW_OUTPUT or --check-direct-otp ROOT, --test-direct-otp ROOT, --test-linked-otp ROOT, --test-traversal-otp ROOT, --test-control-otp ROOT, --test-service-otp ROOT, --test-server-otp ROOT, --test-manager-otp ROOT, --test-library-otp ROOT, --test-compiler-otp ROOT or --test-data-otp ROOT.";
    internal const string Pin = "Direct OTP inputs must match the reviewed tag and source list.";
    internal const string License = "Missing direct OTP source notices or license identifier: ";
    internal const string Source = "Unexpected direct OTP source input: ";
    internal const string Header = "Unexpected or unused direct OTP header: ";
    internal const string Digest = "Pinned OTP input digest changed: ";
    internal const string Module = "Unexpected OTP module or declaration: ";
    internal const string Exports = "OTP source exports differ from the pinned API: ";
    internal const string Unsupported = "Unsupported direct OTP form: ";
    internal const string Lint = "OTP preprocessing or lint rejected: ";
    internal const string Output = "Expected a fresh output directory: ";
    internal const string Regeneration = "Deterministic OTP generation differs: ";
    internal const string Rejected = "Expected the restricted OTP generator to reject: ";
    internal const string Failure = "Unexpected error while generating direct OTP code.";
}
