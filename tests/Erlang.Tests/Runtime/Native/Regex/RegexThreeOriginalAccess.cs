using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class RegexThreeOriginalAccess
{
    internal static byte[] Read(string name)
    {
        byte[] Raw(string file)
        {
            using var stream = typeof(RegexThreeOriginalAccess).Assembly.GetManifestResourceStream(RegexThreeOriginalNames.ResourcePrefix + file)
                ?? throw new InvalidOperationException(RegexThreeOriginalNames.Failure);
            using var output = new MemoryStream();
            stream.CopyTo(output);

            return output.ToArray();
        }
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(Raw(RegexThreeOriginalNames.ResourceManifest))!;
        var bytes = Raw(name);
        if (!manifest.TryGetValue(name, out var expected) || Convert.ToHexString(SHA256.HashData(bytes)) != expected) throw new InvalidOperationException(RegexThreeOriginalNames.Failure);

        return bytes;
    }
}
