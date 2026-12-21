using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class BuiltinContractChecks
{
    internal static Task Run((string Group, string Subject, int Values, int Profiles) group)
    {
        byte[] manifest = Resource(BuiltinContractNames.Manifest);
        if (Convert.ToHexString(SHA256.HashData(manifest)) != BuiltinContractNames.ManifestSha256)
            throw new InvalidDataException(BuiltinContractNames.Failure);
        var digests = JsonSerializer.Deserialize<Dictionary<string, string>>(manifest)
            ?? throw new InvalidDataException(BuiltinContractNames.Failure);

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
            additionalDependencies: [BuiltinContractNames.Records, BuiltinContractNames.Internal, BuiltinContractNames.Debug, BuiltinContractNames.Maps]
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
               var dependencies = new BeamDependencySelection([BuiltinContractNames.Erlang,
                           BuiltinContractNames.PrimFile, BuiltinContractNames.Binary, BuiltinContractNames.Lists,
                           BuiltinContractNames.Maps, BuiltinContractNames.Debug, BuiltinContractNames.Internal]);
               PreparedBeamImage[] images = [
                   scope.Prepare(() => registry.PrepareBeam(HamtOriginalAccess.Resource(BuiltinContractNames.Debug + BuiltinContractNames.BeamExtension), dependencies)),
                           scope.Prepare(() => registry.PrepareBeam(HamtOriginalAccess.Resource(BuiltinContractNames.Internal + BuiltinContractNames.BeamExtension), dependencies))
               ];

               return _ =>
               {
                   if (images.Any(image => image.NativePrimitiveExports.Count != 2)
                   || registry.PublishPreparedBeam(images).Status != BeamPublicationStatus.Published)
                       throw new InvalidDataException(BuiltinContractNames.Failure);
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
        string file = name is BuiltinContractNames.ValuesFile or BuiltinContractNames.StacksFile
            ? group + BuiltinContractNames.Separator + name : name;
        if (name != subject + BuiltinContractNames.BeamExtension
            && name is not (BuiltinContractNames.ValuesFile or BuiltinContractNames.StacksFile))
            return BeamOrdsetsCoreHostChecks.Read(name);

        if (!digests.TryGetValue(file, out string? expected))
            throw new InvalidDataException(BuiltinContractNames.Failure);
        byte[] bytes = Resource(file);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(BuiltinContractNames.Failure);

        return bytes;
    }

    private static byte[] Resource(string name)
    {
        using Stream input = typeof(BuiltinContractChecks).Assembly.GetManifestResourceStream(BuiltinContractNames.Prefix + name)
            ?? throw new InvalidDataException(BuiltinContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        return output.ToArray();
    }
}
