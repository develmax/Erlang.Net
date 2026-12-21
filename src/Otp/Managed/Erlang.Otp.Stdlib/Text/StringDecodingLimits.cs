namespace Erlang;

internal static class StringDecodingLimits
{
    internal const int Latin1Limit = byte.MaxValue + 1;
    internal const int AsciiLimit = 128;
    internal const int CaseOffset = 'a' - 'A';

    internal const int MaximumUtf8ScalarBytes = 4;
}
