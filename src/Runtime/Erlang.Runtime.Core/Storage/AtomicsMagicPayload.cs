using System.Runtime.InteropServices;

namespace Erlang;

[StructLayout(LayoutKind.Sequential)]
internal struct AtomicsMagicPayload
{
    internal int IsSigned;
    internal nuint Length;
}
