namespace Erlang;

internal static class DirectOtpBinaryLayout
{
    internal const int Nibble = 4;
    internal const int NibbleMask = (1 << Nibble) - 1;
    internal const int Word = 16;
    internal const int DoubleWord = 32;
}
