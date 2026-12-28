namespace Erlang;

internal static class KernelSafeLibraryNames
{
    internal const string Kernel = "kernel";
    internal const string Controller = "application_controller";
    internal const string Explicit =
        "Use ManagedKernelSafe or ManagedApplicationEnvironment to select the bounded kernel services.";
    internal static readonly string[] ControllerDependencies =
    [
        ApplicationLibraryNames.Module,
        ErlangModuleNames.Module,
        GenServerLibraryNames.Module,
        InitializationNames.Module,
        IoLibraryDependencies.Formatter,
        ListModuleNames.Module,
        ProplistModuleNames.Module,
        RuntimeEtsFacetNames.Module
    ];
}
