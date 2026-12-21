using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class ReUnicodeOriginalAccess
{
    internal static byte[] Read(string name)
    {
        byte[] Raw(string file)
        {
            using var stream = typeof(ReUnicodeOriginalAccess).Assembly.GetManifestResourceStream(ReUnicodeOriginalNames.Prefix + file)
                ?? throw new InvalidOperationException(ReUnicodeOriginalNames.Failure);
            using var output = new MemoryStream();
            stream.CopyTo(output);

            return output.ToArray();
        }
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(Raw(ReUnicodeOriginalNames.Manifest))
            ?? throw new InvalidOperationException(ReUnicodeOriginalNames.Failure);
        byte[] bytes = Raw(name);
        if (!manifest.TryGetValue(name, out string? hash) || Convert.ToHexString(SHA256.HashData(bytes)) != hash)
            throw new InvalidOperationException(ReUnicodeOriginalNames.Failure);

        return bytes;
    }

    internal static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(ReUnicodeOriginalNames.Failure);
    }
}
