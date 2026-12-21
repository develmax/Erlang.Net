namespace Erlang;

// OTP29.1.1 erl_term.h _HEADER_ARITY_OFFS=6 and MAP_HEADER_* widths 2/8/16.
// These numeric bits occupy real native words immediately before payload cells.
internal static class EncodedMapHeader
{
    internal const int ArityShift = 6;
    internal const int MapTypeBits = 2;
    internal const int MapArityBits = 8;
    internal const nuint MapTag = 0x2c;
    internal const nuint FlatType = 0;
    internal const nuint BitmapType = 1;
    internal const nuint ArrayHeadType = 2;
    internal const nuint BitmapHeadType = 3;
    internal const ushort FullBitmap = ushort.MaxValue;

    internal static nuint Tuple(int arity) => checked((nuint)arity << ArityShift);

    private static nuint Map(nuint type, nuint arity, ushort bitmap)
        => ((((nuint)bitmap << MapArityBits | arity) << MapTypeBits | type) << ArityShift) | MapTag;

    internal static int WordCount(OwnedMapHeader header) => header.Kind switch
    {
        OwnedMapHeaderKind.HamtLeafCons => 0,
        OwnedMapHeaderKind.FlatMap or OwnedMapHeaderKind.HamtHead => 2,
        _ => 1
    };

    internal static nuint First(OwnedMapHeader header) => header.Kind switch
    {
        OwnedMapHeaderKind.FlatKeysTuple or OwnedMapHeaderKind.HamtCollision => Tuple(header.PayloadArity),
        OwnedMapHeaderKind.FlatMap => Map(FlatType, 1, 0),
        OwnedMapHeaderKind.HamtHead => Map(header.Bitmap == FullBitmap ? ArrayHeadType : BitmapHeadType, 1, header.Bitmap),
        OwnedMapHeaderKind.HamtBitmap => Map(BitmapType, 0, header.Bitmap),
        _ => throw new InvalidOperationException(CellStorageNames.InvalidHeader)
    };

    internal static nuint[] Words(OwnedMapHeader header) => WordCount(header) switch
    {
        0 => [],
        1 => [First(header)],
        2 => [First(header), checked((nuint)header.PairCount)],
        _ => throw new InvalidOperationException(CellStorageNames.InvalidHeader)
    };
}
