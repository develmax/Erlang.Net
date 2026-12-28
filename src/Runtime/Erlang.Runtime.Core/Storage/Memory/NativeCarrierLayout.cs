namespace Erlang;

internal static class NativeCarrierLayout
{
    // Bound the bytes retained by a single survivor. Round each start up
    // for an aligned host pointer, atomic words and magic binary headers.
    internal const int MinimumCapacity = 64 * 1024;
    internal const int MaximumCapacity = 1024 * 1024;
    internal const int Alignment = 16;
    internal const int MinimumBlocks = 2;
    internal const int MaximumSharedRequest = MaximumCapacity / MinimumBlocks;

    internal static int Aligned(int bytes) => (bytes + Alignment - 1) & -Alignment;
}
