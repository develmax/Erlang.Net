using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Erlang;

[SupportedOSPlatform("windows")]
[StructLayout(LayoutKind.Sequential)]
internal struct WindowsProcessorInfo
{
    private uint architecture;
    private uint pageSize;
    private nuint minimumApplicationAddress;
    private nuint maximumApplicationAddress;
    private nuint activeProcessorMask;
    private uint numberOfProcessors;
    private uint processorType;
    private uint allocationGranularity;
    private ushort processorLevel;
    private ushort processorRevision;

    [DllImport(ProcessorCapacityNames.WindowsLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void GetSystemInfo(out WindowsProcessorInfo info);

    [DllImport(ProcessorCapacityNames.WindowsLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetCurrentProcess();

    [DllImport(ProcessorCapacityNames.WindowsLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessAffinityMask(nint process, out nuint processMask, out nuint systemMask);

    internal static nuint AvailableProcessors()
        => GetProcessAffinityMask(GetCurrentProcess(), out nuint mask, out _) ? mask : 0;

    internal static ProcessorCapacity Read()
    {
        try
        {
            GetSystemInfo(out var info);
            if (!GetProcessAffinityMask(GetCurrentProcess(), out nuint affinity, out _))
                affinity = 0;

            return ProcessorCapacity.FromWindowsMasks(
                checked((int)info.numberOfProcessors),
                info.activeProcessorMask,
                affinity
            );
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or NotSupportedException)
        {
            return default;
        }
    }
}
