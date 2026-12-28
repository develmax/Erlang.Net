namespace Erlang.Tests;

internal static class IoTextNames
{
    internal const string Digest = "EAD76B7FF749C985C306E4FE4EB54C40CAB19115727272B6A28969704BCE5D92";
    internal const string Fixture = "io_text_contract.etf";
    internal const string Results = "io_text_results.etf";
    internal const string ResultsDigest = "DCE5BB04B3999830160D0BAF8A0E8BB538998FCD1460413090D35261C28CCB9A";
    internal const string Failure = "OTP text formatter contract mismatch";
    internal const string Selection = "otp/io-text-selection";
    internal const string Managed = "otp/io-text-managed";
    internal const string Linked = "otp/io-text-linked";
    internal const string ComparatorManaged = "otp/io-text-comparator-managed";
    internal const string ComparatorLinked = "otp/io-text-comparator-linked";
    internal const string ComparatorPacket = "io_text_compare.etf";
    internal const string ComparatorDigest = "494E67AB475D6542997C7EC979546490515AD409FF50F1A085DF32EDA06D2CE7";
    internal const int ComparatorRows = 220;
    internal const string FirstValue = "a";
    internal const string SecondValue = "b";
    internal const string Compare = "compare";
    internal const string FirstFrameLine = "line";
    internal const string OrderedPretty = "~Kp";
    internal const string OrderedWrite = "~Kw";
    internal const string Repeated = "repeated";
    internal const string Alternate = "alternate";
    internal const string LateFailure = "late_failure";
    internal const string Hidden = "hidden";
    internal const string Nested = "nested";
    internal const string Convert = "characters_to_binary";
    internal const string UnicodeUtil = "unicode_util";
    internal const string Format = "format";
    internal const string Fwrite = "fwrite";
    internal const string Build = "build";
    internal const string BuildText = "build_text";
    internal const string NewLine = "nl";
    internal const string Scan = "scan";
    internal const string ScanFormat = "scan_format";
    internal const string Unscan = "unscan";
    internal const string UnscanFormat = "unscan_format";
    internal const string Indent = "indentation";
    internal const string FwriteG = "fwrite_g";
    internal const string Bformat = "bformat";
    internal const string BuildBin = "build_bin";
    internal const string Control = "~c";
    internal const string VeryWide = "~1048577c";
    internal const string BadArg = "badarg";
    internal const string Undef = "undef";
    internal const string Limit = "system_limit";
    internal const int Total = 732;
    internal const int MaxDiagnostics = 42;
    internal const int Clip = 263;
    internal static readonly (string Name, int Count)[] Groups =
    [
        ("small", 15), ("numbers", 150), ("lists", 65), ("write", 168),
        ("layout", 183), ("limits", 85), ("support", 27), ("errors", 39)
    ];
    internal static readonly (string Name, int Arity)[] LibraryExports =
    [
        (Format, 2), (Format, 3), (Fwrite, 2), (Fwrite, 3), (BuildText, 1), (BuildText, 2), (NewLine, 0),
        (ScanFormat, 2), (UnscanFormat, 1)
    ];
    internal static readonly (string Name, int Arity)[] FormatterExports =
    [
        (Fwrite, 2), (Fwrite, 3), (Build, 1), (Build, 2), (Indent, 2), (FwriteG, 1),
        (Scan, 2), (Unscan, 1)
    ];
}
