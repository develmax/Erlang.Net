using System.Runtime.InteropServices;

namespace Erlang;

// SYSTEM_LOGICAL_PROCESSOR_INFORMATION has a pointer-sized mask, an
// enum and the aligned, 16-byte anonymous union shared by all kinds.
[StructLayout(LayoutKind.Sequential)]
internal struct WindowsProcessorRelationship
{
    internal const int Core = 0;
    internal const int Numa = 1;
    internal const int Package = 3;
    internal nuint Mask;
    internal int Kind;
    private ulong first;
    private ulong second;

    internal readonly int Node => unchecked((int)first);
}
