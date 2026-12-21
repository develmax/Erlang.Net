using System.Runtime.InteropServices;

namespace Erlang;

[StructLayout(LayoutKind.Sequential)]
internal struct PrimFileInformation
{
    internal uint Attributes;
    internal PrimFileTime Creation;
    internal PrimFileTime Access;
    internal PrimFileTime Write;
    internal uint Volume;
    internal uint SizeHigh;
    internal uint SizeLow;
    internal uint Links;
    internal uint IndexHigh;
    internal uint IndexLow;
    internal readonly ulong Size => ((ulong)SizeHigh << PrimFileWindowsNames.NativeWordBits) | SizeLow;
}
