namespace Erlang;

internal static class NifNativeWindowsLoaderNames
{
    internal const string Library = "kernel32.dll";
    internal const uint AlteredSearchPath = 0x00000008;
    // MAXPATHLEN in erl_win_sys.h includes the extension and terminating NUL.
    internal const int MaximumPathBytes = 4096;
    internal const uint ModuleNotFound = 126;
    internal const uint ProcedureNotFound = 127;
}
