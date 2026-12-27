using System.Runtime.InteropServices;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class PhysicalCpu
{
    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetCurrentProcessorNumber();

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetCurrentThread();

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadGroupAffinity(nint thread, out GroupAffinity affinity);

    [StructLayout(LayoutKind.Sequential)]
    private struct GroupAffinity
    {
        internal nuint Mask;
        internal ushort Group;
        private ushort reserved1;
        private ushort reserved2;
        private ushort reserved3;
    }

    internal static (uint Current, nuint Mask) Read()
    {
        if (!GetThreadGroupAffinity(GetCurrentThread(), out var value) || value.Group != 0 || value.Mask == 0)
            throw new InvalidOperationException("Expected a single non-empty Windows processor group.");

        return (GetCurrentProcessorNumber(), value.Mask);
    }
}
