using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class RegexNativeOriginalAccess
{
    internal static byte[] Read(string name)
    {
        byte[] Raw(string file)
        {
            using var stream = typeof(RegexNativeOriginalAccess).Assembly.GetManifestResourceStream(RegexNativeOriginalNames.ResourcePrefix + file)
                ?? throw new InvalidOperationException(RegexNativeOriginalNames.Failure);
            using var output = new MemoryStream();
            stream.CopyTo(output);

            return output.ToArray();
        }
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(Raw(RegexNativeOriginalNames.ResourceManifest))!;
        var bytes = Raw(name);
        if (!manifest.TryGetValue(name, out var expected) || Convert.ToHexString(SHA256.HashData(bytes)) != expected) throw new InvalidOperationException(RegexNativeOriginalNames.Failure);

        return bytes;
    }
}
