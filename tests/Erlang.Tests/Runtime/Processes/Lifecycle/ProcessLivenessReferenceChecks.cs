using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class ProcessLivenessReferenceChecks
{
    internal static Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(ProcessLivenessReferenceNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != ProcessLivenessReferenceNames.ManifestSha256)
            throw new InvalidDataException(ProcessLivenessReferenceNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(ProcessLivenessReferenceNames.Failure);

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
            async runtime => await runtime.InitializeModulesAsync(registry => RuntimeNativePrimitiveProviders.Register(runtime, registry, RuntimeNativePrimitives.PersistentTermCore)),
            encodeInRuntime: true,
            additionalDependencies: [ProcessLivenessReferenceNames.PersistentTerm]
        );
    }

    private static byte[] Read(
        string name,
        string group,
        string subject,
        IReadOnlyDictionary<string, string> digests
    )
    {
        string file = name;
        if (name != subject + ProcessLivenessReferenceNames.BeamExtension
            && name is not (ProcessLivenessReferenceNames.ValuesFile or ProcessLivenessReferenceNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(ProcessLivenessReferenceNames.Failure + file);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(ProcessLivenessReferenceNames.Failure + file + Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(ProcessLivenessReferenceChecks).Assembly.GetManifestResourceStream(ProcessLivenessReferenceNames.Prefix + name)
            ?? throw new InvalidDataException(ProcessLivenessReferenceNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
