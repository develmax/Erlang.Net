namespace Erlang;

internal static class StringModernSource
{
    internal const int GraphemesCall = 278;
    internal const int GraphemesRecursive = 279;
    internal const int GraphemesError = 281;
    internal const int LengthCall = 1147;
    internal const int LengthError = 1150;
    internal const int ReverseCall = 1210;
    internal const int ReverseError = 1213;
    internal const int LengthBinaryGc = 1164;
    internal const int LengthBinaryCp = 1165;
    internal const int LengthBinaryError = 1167;
    internal const int SliceTrailKeepCall = 1266;
    internal const int ReverseBinaryGc = 1220;
    internal const int ReverseBinaryCp = 1221;
    internal const int ReverseBinaryError = 1224;
    internal const int SliceTwoHead = 377;
    internal const int SliceBinaryDropGc = 1252;
    internal const int SliceBinaryDropCp = 1254;
    internal const int SliceBinaryDropError = 1257;
    internal const int SliceBinaryGc = 1296;
    internal const int SliceBinaryCp = 1297;
    internal const int SliceBinaryError = 1300;
    internal const int SliceHead = 404;
    internal const int SliceDropCall = 406;
    internal const int SliceInfinityDropCall = 411;
    internal const int SliceTwoDropCall = 378;
    internal const int SliceDropGc = 1236;
    internal const int SliceDropError = 1239;
    internal const int SliceTrailHead = 1263;
    internal const int SliceTrailError = 1271;
    internal const int SliceListCall = 1281;
    internal const int SliceListError = 1284;
    internal const int SliceListAsciiRecursive = 1279;
    internal const int SliceListRecursive = 1282;
    internal const int PadHead = 460;
    internal const int PadLeadingLength = 461;
    internal const int PadTrailingLength = 464;
    internal const int PadBothLength = 467;
    internal static readonly StringSourceStep Length = new(
        StringSourceNames.LengthList,
        2,
        LengthCall,
        LengthError
    );
    internal static readonly StringSourceStep Reverse = new(
        StringSourceNames.ReverseList,
        2,
        ReverseCall,
        ReverseError
    );
    internal static readonly StringSourceStep Graphemes = new(
        StringFunctionNames.ToGraphemes,
        1,
        GraphemesCall,
        GraphemesError
    );
    internal static readonly StringSourceStep SliceDrop = new(
        StringSourceNames.SliceDropList,
        2,
        SliceDropGc,
        SliceDropError
    );
    internal static readonly StringSourceStep SliceList = new(
        StringSourceNames.SliceList,
        2,
        SliceListCall,
        SliceListError
    );
}
