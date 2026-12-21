namespace Erlang;

internal static class ExternalIdentifierLayout
{
    internal const int HeadWords = 3;
    internal static int MaximumDataWords => (ReferenceIdentityLayout.MaximumWords + 1 + NativeWordLayout.UintsPerWord - 1) / NativeWordLayout.UintsPerWord;
    internal const int HeaderWords = 1;
    internal const int NodeWord = 1;
    internal const int NextWord = 2;
    internal const int DataWord = 3;
    internal const int UintBits = 32;
    internal const int HeaderShift = 6;
    internal const nuint PidTag = 0x30;
    internal const nuint PortTag = 0x34;
    internal const nuint ReferenceTag = 0x38;
    internal const string Invalid = "Invalid external identifier descriptor";
    internal const string Platform = "External identifier descriptors require little-endian 32-bit or 64-bit words";

    internal static bool IsKind(NativeOffheapKind kind) => kind is NativeOffheapKind.ExternalPid
        or NativeOffheapKind.ExternalPort or NativeOffheapKind.ExternalReference;

    internal static nuint Header(NativeOffheapKind kind, int dataWords)
        => ((nuint)(HeadWords + dataWords - 1) << HeaderShift) | (kind switch
        {
            NativeOffheapKind.ExternalPid => PidTag,
            NativeOffheapKind.ExternalPort => PortTag,
            NativeOffheapKind.ExternalReference => ReferenceTag,
            _ => throw new InvalidOperationException(Invalid)
        });
}
