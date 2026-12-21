using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class ArithmeticContractChecks
{
    internal static Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(ArithmeticContractNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != ArithmeticContractNames.ManifestSha256)
            throw new InvalidDataException(ArithmeticContractNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(ArithmeticContractNames.Failure);

        return BeamOrdsetsCoreHostChecks.RunSubject(
            group.Subject,
            name => Read(
                name,
                group.Group,
                group.Subject,
                digests
            ),
            group.Values,
            group.Profiles,
            DebugSameHostAccess.Initialize
        );
    }

    private static byte[] Read(
        string name,
        string group,
        string subject,
        IReadOnlyDictionary<string, string> digests
    )
    {
        string file = name is ArithmeticContractNames.ValuesFile or ArithmeticContractNames.StacksFile
            ? group + ArithmeticContractNames.Separator + name : name;
        if (name != subject + ArithmeticContractNames.BeamExtension
            && name is not (ArithmeticContractNames.ValuesFile or ArithmeticContractNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(ArithmeticContractNames.Failure);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(ArithmeticContractNames.Failure);

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(ArithmeticContractChecks).Assembly.GetManifestResourceStream(ArithmeticContractNames.Prefix + name)
            ?? throw new InvalidDataException(ArithmeticContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
