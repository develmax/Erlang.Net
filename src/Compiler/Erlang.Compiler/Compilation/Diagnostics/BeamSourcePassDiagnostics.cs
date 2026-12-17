namespace Erlang.Compiler;

internal static class BeamSourcePassDiagnostics
{
    internal const string MissingTransformedDebugInfo = "The managed compiler did not return transformed abstract forms in its debug information.";
    internal const string OneTransform = "Exactly one explicitly selected deferred parse transform is required.";
    internal const string MissingForms = "The release source did not produce complete abstract forms.";

    internal static string Failed(Term? result) => $"The managed compiler passes returned {result}.";

    internal static string WorkerExit(Term reason) => $"The managed compiler worker exited with {reason}.";
}
