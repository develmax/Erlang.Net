using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class OperatorContractChecks
{
    internal static Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(OperatorContractNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != OperatorContractNames.ManifestSha256)
            throw new InvalidDataException(OperatorContractNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(OperatorContractNames.Failure);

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
        string file = name is OperatorContractNames.ValuesFile or OperatorContractNames.StacksFile
            ? group + OperatorContractNames.Separator + name : name;
        if (name != subject + OperatorContractNames.BeamExtension
            && name is not (OperatorContractNames.ValuesFile or OperatorContractNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(OperatorContractNames.Failure);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(OperatorContractNames.Failure);

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(OperatorContractChecks).Assembly.GetManifestResourceStream(OperatorContractNames.Prefix + name)
            ?? throw new InvalidDataException(OperatorContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
