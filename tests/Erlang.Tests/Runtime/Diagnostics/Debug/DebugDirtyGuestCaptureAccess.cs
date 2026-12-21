using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class DebugDirtyGuestCaptureAccess
{
    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using Stream? input = typeof(DebugDirtyGuestCaptureAccess).Assembly.GetManifestResourceStream(DebugDirtyOriginalNames.AdapterPrefix565 + file);
            if (input is null) throw new InvalidOperationException(DebugDirtyOriginalNames.AdapterMissing565);
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(DebugDirtyOriginalNames.AdapterManifest565))!;
        DebugDirtyOriginalAccess.Require(hashes.Count == 2
            && hashes.ContainsKey(DebugDirtyOriginalNames.AdapterSource565)
            && hashes.ContainsKey(DebugDirtyOriginalNames.AdapterBeam565));
        byte[] bytes = Read(name);
        DebugDirtyOriginalAccess.Require(hashes.TryGetValue(name, out string? hash)
            && hash == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }
}
