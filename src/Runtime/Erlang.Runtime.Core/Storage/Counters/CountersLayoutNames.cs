namespace Erlang;

internal static class CountersLayoutNames
{
    // Native-word Binary.orig_bytes and aligned ErtsMagicBinary payload.
    internal static ulong BinaryPrefixBytes => (ulong)NativeMagicLayout.BinaryDataOffset;
    internal static ulong MagicDataOffset => (ulong)NativeMagicLayout.AlignedDataOffset;
}
