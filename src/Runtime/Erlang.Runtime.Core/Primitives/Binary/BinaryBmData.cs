using System.Runtime.InteropServices;

namespace Erlang;

[StructLayout(LayoutKind.Sequential)]
internal struct BinaryBmData
{
    internal nint Needle;
    internal nint Length;
    internal nint BadShift;
    internal nint GoodShift;
}
