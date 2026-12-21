using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Erlang;

internal static class PrimFileWindowsNative
{
    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.FullPath, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    internal static extern uint FullPath(
        string input,
        uint capacity,
        [Out] char[]? result,
        IntPtr part
    );

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.Create, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    internal static extern SafeFileHandle Open(
        string path,
        uint access,
        uint sharing,
        IntPtr security,
        uint mode,
        uint flags,
        IntPtr template
    );

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.Attributes, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    internal static extern uint Attributes(string path);

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.Information, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool Information(SafeFileHandle handle, out PrimFileInformation result);

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.Read, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe extern bool Read(
        SafeFileHandle handle,
        byte* output,
        uint count,
        out uint read,
        IntPtr overlapped
    );

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.First, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    internal static extern IntPtr First(string path, out PrimFileFindData result);

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.Next, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool Next(IntPtr search, out PrimFileFindData result);

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.CloseSearch, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseSearch(IntPtr search);

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.FinalPath, CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    internal static extern uint FinalPath(
        SafeFileHandle handle,
        [Out] char[]? result,
        uint capacity,
        uint flags
    );

    [DllImport(PrimFileWindowsNames.Kernel, EntryPoint = PrimFileWindowsNames.DeviceControl, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeviceControl(
        SafeFileHandle handle,
        uint code,
        IntPtr input,
        uint inputSize,
        [Out] byte[] output,
        uint outputSize,
        out uint returned,
        IntPtr overlapped
    );

    [DllImport(PrimFileWindowsNames.Runtime, EntryPoint = PrimFileWindowsNames.WorkingDirectory, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern IntPtr WorkingDirectory(int drive, [Out] char[] output, int capacity);
}
