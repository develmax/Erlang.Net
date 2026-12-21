using System.Runtime.InteropServices;

namespace Erlang;

// Field view; release ARCH_32 tail padding is included by NativeResourceMagic.UserOffset527.
[StructLayout(LayoutKind.Sequential)]
internal struct NativeResourceHeader
{
    internal nint Type;
    internal nint Monitors;
}
