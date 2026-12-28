internal static class InventoryDiagnostics
{
    internal const string Usage = "Usage: Erlang.OtpInventory <repository> <otp-root> <capture.json> <source-inventory.json> <output> [--check]";
    internal const string StartupImage = "Unexpected image in the Managed selection";
    internal const string StartupExports = "Startup and registry export sets differ";
    internal const string UnexpectedOwner = "Unexpected source owner for a C# registration";
    internal const string MissingPrimitive = "NativePrimitiveSignature";
    internal const string Baseline = "Inventory, ledger, source or installed runtime does not match the project baseline";
    internal const string Admission = "Duplicate, missing or conflicting oracle data";
    internal const string Bifs = "The bif.tab inventory and erlang:system_info(snifs) are different";
    internal const string Registrations = "Registered MFA identities and ledger entries are different";
    internal const string OriginalCatalog = "Original image catalog differs from the installed OTP distribution";

    internal static string RuntimeOnly(string[] unexpected)
        => $"Runtime registrations missing from the installed OTP distribution include {string.Join(", ", unexpected)}";

    internal static string IncompleteSelection(string profile, IEnumerable<string> modules)
        => $"Missing explicit choices in {profile} for {string.Join(", ", modules)}";

    internal static string Component(string name) => $"No public registration probe for the component {name}";

    internal static string Image(string name) => $"Prepared image identity mismatch for {name}";

    internal static string FileMismatch(string name) => $"Missing or stale input {name}";

    internal static string Drift(string name) => $"Regenerate the inventory after reviewing differences in {name}";
}
