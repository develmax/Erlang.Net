namespace Erlang;

internal static class RandLibraryNames
{
    internal const string Module = "rand";

    internal static readonly string[] Required =
    [
        ErlangModuleNames.Module,
        ListModuleNames.Module,
        MathNativeNames.Module
    ];
}
