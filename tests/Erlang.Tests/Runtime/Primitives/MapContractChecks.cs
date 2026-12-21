using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class MapContractChecks
{
    internal static Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(MapContractNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != MapContractNames.ManifestSha256)
            throw new InvalidDataException(MapContractNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(MapContractNames.Failure);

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
            Initialize,
            encodeInRuntime: true,
            additionalDependencies: [MapContractNames.Records, MapContractNames.Internal, MapContractNames.Debug]
        );
    }

    private static async Task Initialize(ProcessRuntime runtime)
        => await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            async (registry, scope) =>
           {
               await runtime.InitializeModulesAsync(_ =>
               {
                   RuntimeBootstrapHamtMap430.Register(runtime, registry);
               });
               var dependencies = new BeamDependencySelection([MapContractNames.Erlang,
                           MapContractNames.PrimFile, MapContractNames.Binary, MapContractNames.Lists,
                           MapContractNames.Maps, MapContractNames.Debug, MapContractNames.Internal]);
               PreparedBeamImage[] images = [
                   scope.Prepare(() => registry.PrepareBeam(HamtOriginalAccess.Resource(MapContractNames.Debug + MapContractNames.BeamExtension), dependencies)),
                           scope.Prepare(() => registry.PrepareBeam(HamtOriginalAccess.Resource(MapContractNames.Internal + MapContractNames.BeamExtension), dependencies))
               ];

               return _ =>
               {
                   if (images.Any(image => image.NativePrimitiveExports.Count != 2)
                   || registry.PublishPreparedBeam(images).Status != BeamPublicationStatus.Published)
                       throw new InvalidDataException(MapContractNames.Failure);
               };
           }
        );

    private static byte[] Read(
        string name,
        string group,
        string subject,
        IReadOnlyDictionary<string, string> digests
    )
    {
        string file = name is MapContractNames.ValuesFile or MapContractNames.StacksFile
            ? group + MapContractNames.Separator + name : name;
        if (name != subject + MapContractNames.BeamExtension
            && name is not (MapContractNames.ValuesFile or MapContractNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(MapContractNames.Failure);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(MapContractNames.Failure);

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(MapContractChecks).Assembly.GetManifestResourceStream(MapContractNames.Prefix + name)
            ?? throw new InvalidDataException(MapContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
