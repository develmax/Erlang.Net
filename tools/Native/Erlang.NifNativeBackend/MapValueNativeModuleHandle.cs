using System.Runtime.InteropServices;

namespace Erlang.NifNativeBackend;

internal static class MapValueNativeModuleHandle
{
    [DllImport(
        MapValueCallbackNames.WindowsKernelLibrary,
        EntryPoint = MapValueCallbackNames.WindowsModuleQuery,
        CharSet = CharSet.Unicode,
        ExactSpelling = true
    )]
    internal static extern nint Find(string absoluteLibraryPath);
}
