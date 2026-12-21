using System.Runtime.InteropServices;

namespace Erlang.NifNativeBackend;

internal static class MapReentryNativeModuleHandle
{
    [DllImport(
        MapReentryCallbackNames.WindowsKernelLibrary,
        EntryPoint = MapReentryCallbackNames.WindowsModuleQuery,
        CharSet = CharSet.Unicode,
        ExactSpelling = true
    )]
    internal static extern nint Find(string absoluteLibraryPath);
}
