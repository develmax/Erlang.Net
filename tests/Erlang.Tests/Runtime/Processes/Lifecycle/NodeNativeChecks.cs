using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class NodeNativeChecks
{
    internal static Task Run((string Family, string Subject, int Values, int Profiles, bool Atomics, string ManifestHash) group)
    {
        string prefix = NodeNativeNames.Prefix + group.Family + NodeNativeNames.Separator;
        byte[] manifest = Resource(prefix, NodeNativeNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != group.ManifestHash)
            throw new InvalidDataException(NodeNativeNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(NodeNativeNames.Failure);

        byte[] Read(string name)
        {
            if (name != group.Subject + NodeNativeNames.BeamExtension
                && name is not (NodeNativeNames.ValuesFile or NodeNativeNames.StacksFile))
                return BeamOrdsetsCoreHostChecks.Read(name);
            byte[] bytes = Resource(prefix, name);
            if (!digests.TryGetValue(name, out string? expected)
                || Convert.ToHexString(SHA256.HashData(bytes)) != expected)
                throw new InvalidDataException(NodeNativeNames.Failure);

            return bytes;
        }

        return BeamOrdsetsCoreHostChecks.RunSubject(
            group.Subject,
            Read,
            group.Values,
            group.Profiles,
            group.Atomics ? InitializeAtomics : null,
            encodeInRuntime: true,
            additionalDependencies: [AtomicsHostNames.Atomics, AtomicsHostNames.Internal]
        );
    }

    private static async Task InitializeAtomics(ProcessRuntime runtime)
        => await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            async (registry, scope) =>
           {
               await runtime.InitializeModulesAsync(_ =>
               {
                   RuntimeBootstrapAtomics.Register(runtime, registry);
               });
               PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(
                   AtomicsHostAccess.Resource(AtomicsHostNames.Atomics + AtomicsHostNames.Beam),
                   new BeamDependencySelection([AtomicsHostNames.Runtime, AtomicsHostNames.Internal])
               ));

               return _ =>
               {
                   if (registry.PublishPreparedBeam([image]).Status != BeamPublicationStatus.Published)
                       throw new InvalidDataException(NodeNativeNames.Failure);
               };
           }
        );

    private static byte[] Resource(string prefix, string name)
    {
        using Stream input = typeof(NodeNativeChecks).Assembly.GetManifestResourceStream(prefix + name)
            ?? throw new InvalidDataException(NodeNativeNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
