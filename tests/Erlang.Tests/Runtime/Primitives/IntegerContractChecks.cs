using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class IntegerContractChecks
{
    internal static Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(IntegerContractNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != IntegerContractNames.ManifestSha256)
            throw new InvalidDataException(IntegerContractNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(IntegerContractNames.Failure);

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
        string file = name is IntegerContractNames.ValuesFile or IntegerContractNames.StacksFile
            ? group + IntegerContractNames.Separator + name : name;
        if (name != subject + IntegerContractNames.BeamExtension
            && name is not (IntegerContractNames.ValuesFile or IntegerContractNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(IntegerContractNames.Failure);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(IntegerContractNames.Failure);

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(IntegerContractChecks).Assembly.GetManifestResourceStream(IntegerContractNames.Prefix + name)
            ?? throw new InvalidDataException(IntegerContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
