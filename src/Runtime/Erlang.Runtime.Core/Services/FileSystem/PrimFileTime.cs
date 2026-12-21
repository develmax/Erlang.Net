using System.Runtime.InteropServices;

namespace Erlang;

[StructLayout(LayoutKind.Sequential)]
internal struct PrimFileTime
{
    internal uint Low;
    internal uint High;
    internal readonly ulong Bits => ((ulong)High << PrimFileWindowsNames.NativeWordBits) | Low;
}
