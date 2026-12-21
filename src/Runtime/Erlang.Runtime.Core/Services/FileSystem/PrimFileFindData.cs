using System.Runtime.InteropServices;

namespace Erlang;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct PrimFileFindData
{
    internal uint Attributes;
    internal PrimFileTime Creation;
    internal PrimFileTime Access;
    internal PrimFileTime Write;
    internal uint SizeHigh;
    internal uint SizeLow;
    internal uint Reserved0;
    internal uint Reserved1;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
    internal string Name;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
    internal string Alternate;
}
