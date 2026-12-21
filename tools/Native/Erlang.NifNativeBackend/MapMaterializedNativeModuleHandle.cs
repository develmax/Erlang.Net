using System.Runtime.InteropServices;

namespace Erlang.NifNativeBackend;

internal static class MapMaterializedNativeModuleHandle
{
    [DllImport(
        MapMaterializedCallbackNames.WindowsKernelLibrary,
        EntryPoint = MapMaterializedCallbackNames.WindowsModuleQuery,
        CharSet = CharSet.Unicode,
        ExactSpelling = true
    )]
    internal static extern nint Find(string absoluteLibraryPath);
}
