using System.Numerics;
using System.Text;

namespace Erlang.Compiler;

internal static class DocumentationCharacters
{
    private const int MaximumCodePoint = 0x10ffff;

    internal static bool IsScalar(BigInteger value) =>
        value >= 0 && value <= MaximumCodePoint && Rune.IsValid((int)value);
}
