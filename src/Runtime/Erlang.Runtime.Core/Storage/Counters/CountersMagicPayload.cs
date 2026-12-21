using System.Runtime.InteropServices;

namespace Erlang;

[StructLayout(LayoutKind.Sequential)]
internal struct CountersMagicPayload
{
    internal nuint Length;
#if DEBUG
    internal nuint CacheLineCount;
#endif
}
