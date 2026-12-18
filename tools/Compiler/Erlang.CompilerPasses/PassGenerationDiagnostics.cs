internal static class PassGenerationDiagnostics
{
    public const string Usage = "Usage: Erlang.CompilerPasses <source staging root> <empty output directory> [--asn1]";
    public const string NonEmpty = "Pass generation requires an empty destination.";
    public const string IncompleteManifest = "The compiler source manifest is incomplete.";
    public const string InvalidArity = "An OTP compiler clause has inconsistent arity.";

    public static string Input(string path) => $"Unpinned compiler input or digest mismatch in {path}.";

    public static string Missing(string module, string name, int arity) => $"Missing compiler entry point {module}:{name}/{arity}.";

    public static string Translation(string module, string name, int arity) => $"Cannot translate {module}:{name}/{arity}.";
}
