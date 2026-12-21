using System.Runtime.InteropServices;

namespace Erlang.NifNativeBackend;

internal static class MapCollisionNativeModuleHandle
{
    [DllImport(
        MapCollisionCallbackNames.WindowsKernelLibrary,
        EntryPoint = MapCollisionCallbackNames.WindowsModuleQuery,
        CharSet = CharSet.Unicode,
        ExactSpelling = true
    )]
    internal static extern nint Find(string absoluteLibraryPath);
}
