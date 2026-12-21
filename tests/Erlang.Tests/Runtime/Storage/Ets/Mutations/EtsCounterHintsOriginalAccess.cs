using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class EtsCounterHintsOriginalAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsCounterHintsOriginalNames.Failure);
    }

    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using var input = typeof(EtsCounterHintsOriginalAccess).Assembly.GetManifestResourceStream(EtsCounterHintsOriginalNames.Prefix + file)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(EtsCounterHintsOriginalNames.Manifest))!;
        byte[] bytes = Read(name);
        Require(hashes.TryGetValue(name, out string? hash) && hash == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }
}
