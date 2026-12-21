using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class AtomContractChecks
{
    internal static async Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(AtomContractNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != AtomContractNames.ManifestSha256)
            throw new InvalidDataException(AtomContractNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(AtomContractNames.Failure);

        await BeamOrdsetsCoreHostChecks.RunSubject(
            group.Subject,
            name => Read(
                name,
                group.Group,
                group.Subject,
                digests
            ),
            group.Values,
            group.Profiles,
            group.Group == AtomContractNames.IdentityGroup ? DebugSameHostAccess.Initialize : null
        );
        if (group.Group == AtomContractNames.IdentityGroup)
            await VmConstantPoolChecks.Run();
    }

    private static byte[] Read(
        string name,
        string group,
        string subject,
        IReadOnlyDictionary<string, string> digests
    )
    {
        string file = name is AtomContractNames.ValuesFile or AtomContractNames.StacksFile
            ? group + AtomContractNames.Separator + name : name;
        if (name != subject + AtomContractNames.BeamExtension
            && name is not (AtomContractNames.ValuesFile or AtomContractNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(AtomContractNames.Failure);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(AtomContractNames.Failure);

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(AtomContractChecks).Assembly.GetManifestResourceStream(AtomContractNames.Prefix + name)
            ?? throw new InvalidDataException(AtomContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
