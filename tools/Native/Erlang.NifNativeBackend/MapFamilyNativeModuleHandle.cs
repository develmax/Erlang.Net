using System.Runtime.InteropServices;

namespace Erlang.NifNativeBackend;

internal static class MapFamilyNativeModuleHandle
{
    [DllImport(
        MapFamilyCallbackNames.WindowsKernelLibrary,
        EntryPoint = MapFamilyCallbackNames.WindowsModuleQuery,
        CharSet = CharSet.Unicode,
        ExactSpelling = true
    )]
    internal static extern nint Find(string absoluteLibraryPath);
}
