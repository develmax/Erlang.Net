namespace Erlang.Compiler;

internal static class BeamSourcePassDiagnostics
{
    internal const string MissingForms = "The release source did not produce complete abstract forms.";

    internal static string Failed(Term result) => $"The managed compiler passes returned {result}.";
}
