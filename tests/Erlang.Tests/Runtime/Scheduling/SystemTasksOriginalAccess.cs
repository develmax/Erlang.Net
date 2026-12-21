using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class SystemTasksOriginalAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(SystemTasksOriginalNames.Failure);
    }

    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using var input = typeof(SystemTasksOriginalAccess).Assembly.GetManifestResourceStream(SystemTasksOriginalNames.Prefix + file)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(SystemTasksOriginalNames.Manifest))!;
        byte[] bytes = Read(name);
        Require(hashes.TryGetValue(name, out string? hash) && hash == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }
}
