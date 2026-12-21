namespace Erlang;

internal static class NativeOffheapNames
{
    // Pinned ARCH_64 known-endian ErtsMRefThing and BinRef share these offsets.
    internal const int Words = 3;
    internal const int HeaderWords = 1;
    internal const int DataWords = 2;
    internal const int BinaryWord = 1;
    internal const int NextWord = 2;
    internal const nuint BinaryHeader = 0xA8;

    internal static nuint Header(NativeOffheapKind kind) => kind switch
    {
        NativeOffheapKind.MagicReference => MagicReferenceNames.Header,
        NativeOffheapKind.BinaryReference => BinaryHeader,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
