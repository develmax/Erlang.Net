namespace Erlang;

internal static class CalendarLibraryNames
{
    internal const string Module = "calendar";

    internal static readonly string[] Required =
    [
        ErlangModuleNames.Module,
        ListModuleNames.Module,
        ProplistModuleNames.Module
    ];
}
