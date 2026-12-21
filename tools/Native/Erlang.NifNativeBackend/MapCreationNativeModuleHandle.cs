using System.Runtime.InteropServices;

namespace Erlang.NifNativeBackend;

internal static class MapCreationNativeModuleHandle
{
    [DllImport(
        MapCreationCallbackNames.WindowsKernelLibrary,
        EntryPoint = MapCreationCallbackNames.WindowsModuleQuery,
        CharSet = CharSet.Unicode,
        ExactSpelling = true
    )]
    internal static extern nint Find(string absoluteLibraryPath);
}
