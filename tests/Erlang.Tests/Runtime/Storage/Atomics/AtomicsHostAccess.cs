using System.Security.Cryptography;
using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class AtomicsHostAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(AtomicsHostNames.Failure);
    }

    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using var input = typeof(AtomicsHostAccess).Assembly.GetManifestResourceStream(AtomicsHostNames.Prefix + file)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(AtomicsHostNames.Manifest))!;
        byte[] bytes = Read(name);
        Require(hashes.TryGetValue(name, out string? hash) && hash == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }

    internal static async Task<ProcessRuntime> Create()
    {
        var runtime = new ProcessRuntime();
        try
        {
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                runtime,
                async (registry, scope) =>
            {
                await runtime.InitializeModulesAsync(_ =>
                {
                    RuntimeBootstrapAtomics.Register(runtime, registry);
                });
                var dependencies = new BeamDependencySelection([AtomicsHostNames.Runtime,AtomicsHostNames.Internal,
                                AtomicsHostNames.Atomics,AtomicsHostNames.Lists,AtomicsHostNames.Maps]);
                var images = new[] { AtomicsHostNames.Atomics, AtomicsHostNames.Lists, AtomicsHostNames.Maps }
                    .Select(module => scope.Prepare(() => registry.PrepareBeam(Resource(module + AtomicsHostNames.Beam), dependencies))).ToArray();
                PreparedBeamImage atomics = images[0];
                Require(atomics.NativePrimitiveExports.Count == AtomicsHostNames.Natives);

                return _ =>
                {
                    Require(registry.PublishPreparedBeam(images).Status == BeamPublicationStatus.Published);
                    var exports = registry.Exports.Where(export => export.Module == AtomicsHostNames.Atomics).ToArray();
                    Require(exports.Length == AtomicsHostNames.Exports);
                    foreach (var export in exports)
                        Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), atomics));
                };
            }
            );

            return runtime;
        }
        catch (Exception original)
        {
            try
            {
                await runtime.DisposeAsync();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }

    internal static Task<Term> Call(
        RuntimeNodeFoundationHostActor actor,
        ProcessRuntime runtime,
        string function,
        params Term[] arguments
    )
        => actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            AtomicsHostNames.Atomics,
            function,
            arguments
        ));
}
