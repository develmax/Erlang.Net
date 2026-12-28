using System.Buffers;
using System.Text;

namespace Erlang;

internal static class DirectOtpUtf8
{
    // An unbound /utf8 element must consume one valid Unicode scalar.
    // Trailing /binary data is unconstrained and need not be UTF-8.
    internal static bool AfterAscii(Term value, byte prefix)
    {
        if (value is not BitString { IsBinary: true } binary)
            return false;
        var bytes = binary.ByteSpan;

        return bytes.Length >= 2 && bytes[0] == prefix
            && Rune.DecodeFromUtf8(bytes[1..], out _, out _) == OperationStatus.Done;
    }
}
