namespace Erlang.Compiler.Passes;

internal static class PassDiagnostics
{
    public const string FunctionContext = "Erlang compiler function context";
    public const string MissingAsnSession = "No active ASN.1 compiler session.";
    public const string MissingAsnOutput = "The ASN.1 compiler did not emit an Erlang source file.";
    public const string InvalidAsnOutput = "The ASN.1 compiler produced an invalid output path.";

    public static string AsnFailed(string reason) => $"ASN.1 compilation failed: {reason}";

    public const string MissingSession = "The compiler process is not active on this thread.";
    public const string MissingForms = "The release compiler requires complete abstract forms.";

    public static string ExternalCoreTransform(string module) =>
        $"The requested Core transform {module}:core_transform/2 is not available.";

    public static CompileException ParseFailed(string detail, int offset = 0) =>
        new(CompilerDiagnosticCodes.Syntax, $"Source parsing failed: {detail}", offset);

    public static CompileException AdjacentStrings(int offset) =>
        new(CompilerDiagnosticCodes.Syntax, LexerDiagnostics.StringSeparatorRequired, offset);

    public static CompileException UnsupportedTransform(string module) =>
        new(CompilerDiagnosticCodes.UnsupportedSyntax, $"No parse transform selected for {module}.", 0);

    public static CompileException LintFailed(
        string detail,
        int offset = 0,
        string code = CompilerDiagnosticCodes.Syntax
    ) => new(code, $"Source validation failed: {detail}", offset);

    public static CompileException LintCrash(string detail) =>
        new(CompilerDiagnosticCodes.Syntax, $"Source validation failed in lint_module: {detail}", 0);

    public static string TransformFailed(string detail) =>
        $"The transform did not return a valid annotation-preserving module: {detail}";

    public static string UnsupportedValue(string type) => $"Unsupported compiler term representation {type}.";

    public static string UnknownTransform(string transform) => $"No C# provider is installed for the parse transform {transform}.";

    public static string ObsoleteOption(string option) => $"Obsolete compile option {option}.";

    public static string PassFailed(string response) => $"The compiler pass failed with {response}.";

    public static string ValidationFailed(string level, string response) => $"BEAM {level} validation failed with {response}.";

    public static string MissingPrimitive(string module, string name, int arity) => $"Unsupported compiler primitive {module}:{name}/{arity}.";

    public static string MissingClause(string module, string name, string arguments) => $"No matching compiler clause in {module}:{name} for {arguments}.";
}
