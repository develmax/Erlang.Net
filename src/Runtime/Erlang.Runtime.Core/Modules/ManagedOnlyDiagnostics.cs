namespace Erlang;

internal static class ManagedOnlyDiagnostics
{
    internal const string NotEnabled = "Managed-only execution was not enabled for this runtime.";
    internal const string Startup = "BEAM startup selection";
    internal const string Manifest = "BEAM manifest selection";
    internal const string Prepare = "BEAM image preparation";
    internal const string Publish = "BEAM image publication";
    internal const string OnLoad = "BEAM on_load staging";
    internal const string Execute = "BEAM execution";
    internal const string ExternalPort = "external port process";
    internal const string ExternalDriver = "external driver host";

    internal static string Rejected(
        string operation,
        string? module,
        string? function,
        int? arity
    )
    {
        string target = module is null ? string.Empty : function is null ? $" ({module})" : $" ({module}:{function}/{arity})";

        return $"Managed-only execution rejected {operation}{target}.";
    }
}
