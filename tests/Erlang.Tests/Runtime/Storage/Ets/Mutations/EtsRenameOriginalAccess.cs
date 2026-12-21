using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class EtsRenameOriginalAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsRenameOriginalNames.Failure);
    }

    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using var input = typeof(EtsRenameOriginalAccess).Assembly.GetManifestResourceStream(EtsRenameOriginalNames.Prefix + file)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(EtsRenameOriginalNames.Manifest))!;
        byte[] bytes = Read(name);
        Require(hashes.TryGetValue(name, out string? hash) && hash == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }
}
