using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class TupleMutationChecks
{
    internal static Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(TupleMutationNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != TupleMutationNames.ManifestSha256)
            throw new InvalidDataException(TupleMutationNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(TupleMutationNames.Failure);

        return BeamOrdsetsCoreHostChecks.RunSubject(
            group.Subject,
            name => Read(
                name,
                group.Group,
                group.Subject,
                digests
            ),
            group.Values,
            group.Profiles
        );
    }

    private static byte[] Read(
        string name,
        string group,
        string subject,
        IReadOnlyDictionary<string, string> digests
    )
    {
        string file = name is TupleMutationNames.ValuesFile or TupleMutationNames.StacksFile
            ? group + TupleMutationNames.Separator + name : name;
        if (name != subject + TupleMutationNames.BeamExtension
            && name is not (TupleMutationNames.ValuesFile or TupleMutationNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(TupleMutationNames.Failure);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(TupleMutationNames.Failure);

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(TupleMutationChecks).Assembly.GetManifestResourceStream(TupleMutationNames.Prefix + name)
            ?? throw new InvalidDataException(TupleMutationNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
