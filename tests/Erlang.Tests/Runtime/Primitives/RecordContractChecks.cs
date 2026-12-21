using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class RecordContractChecks
{
    internal static Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(RecordContractNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != RecordContractNames.ManifestSha256)
            throw new InvalidDataException(RecordContractNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(RecordContractNames.Failure);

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
            additionalDependencies: [RecordContractNames.Records, RecordContractNames.Internal, RecordContractNames.Debug, RecordContractNames.Maps]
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
               var dependencies = new BeamDependencySelection([RecordContractNames.Erlang,
                           RecordContractNames.PrimFile, RecordContractNames.Binary, RecordContractNames.Lists,
                           RecordContractNames.Maps, RecordContractNames.Debug, RecordContractNames.Internal]);
               PreparedBeamImage[] images = [
                   scope.Prepare(() => registry.PrepareBeam(HamtOriginalAccess.Resource(RecordContractNames.Debug + RecordContractNames.BeamExtension), dependencies)),
                           scope.Prepare(() => registry.PrepareBeam(HamtOriginalAccess.Resource(RecordContractNames.Internal + RecordContractNames.BeamExtension), dependencies))
               ];

               return _ =>
               {
                   if (images.Any(image => image.NativePrimitiveExports.Count != 2)
                   || registry.PublishPreparedBeam(images).Status != BeamPublicationStatus.Published)
                       throw new InvalidDataException(RecordContractNames.Failure);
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
        string file = name is RecordContractNames.ValuesFile or RecordContractNames.StacksFile
            ? group + RecordContractNames.Separator + name : name;
        if (name != subject + RecordContractNames.BeamExtension
            && name is not (RecordContractNames.ValuesFile or RecordContractNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(RecordContractNames.Failure);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(RecordContractNames.Failure);

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(RecordContractChecks).Assembly.GetManifestResourceStream(RecordContractNames.Prefix + name)
            ?? throw new InvalidDataException(RecordContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
