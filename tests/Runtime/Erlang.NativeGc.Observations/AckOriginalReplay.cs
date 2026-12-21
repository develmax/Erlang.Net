using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

// Fresh pinned BEAM inputs only; historical425 resources/expectations unchanged.
internal static class AckOriginalReplay
{
    internal static async Task Run(
        string inputDirectory,
        string outputDirectory,
        string profile,
        string inputSeal
    )
    {
        bool owned = profile switch
        {
            AckOriginalReplayNames.Ordinary => false,
            AckOriginalReplayNames.Private => true,
            _ => throw new ArgumentException(nameof(profile))
        };
        string input = Path.GetFullPath(inputDirectory), output = Path.GetFullPath(outputDirectory);
        if (Directory.Exists(output)) throw new IOException(AckOriginalReplayNames.OutputExists);
        Directory.CreateDirectory(output);
        string manifestPath = Path.Combine(input, AckOriginalReplayNames.Inputs);
        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
        Require(Convert.ToHexString(SHA256.HashData(manifestBytes)) == inputSeal.ToUpperInvariant());
        using var manifest = JsonDocument.Parse(manifestBytes);
        var images = new Dictionary<string, byte[]>();
        foreach (var row in manifest.RootElement.GetProperty(AckOriginalReplayNames.Files).EnumerateArray())
        {
            string name = row.GetProperty(AckOriginalReplayNames.Name).GetString()!;
            Require(name is AckOriginalReplayNames.Facet or AckOriginalReplayNames.Worker);
            byte[] bytes = File.ReadAllBytes(Path.Combine(input, name));
            Require(bytes.LongLength == row.GetProperty(AckOriginalReplayNames.Bytes).GetInt64()
                && Convert.ToHexString(SHA256.HashData(bytes)) == row.GetProperty(AckOriginalReplayNames.Sha).GetString());
            images.Add(name, bytes);
        }
        Require(images.Count == AckOriginalReplayNames.ImageCount);
        var errors = new List<string>();
        var captured = new List<string>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        PreparedBeamImage? facet = null, worker = null;
        try
        {
            runtime = OwnedGuestRuntimeFactory.Create(owned);
            ProcessRuntime owner = runtime;
            var dependencies = new BeamDependencySelection(AckOriginalReplayNames.Dependencies);
            facet = owner.Modules.PrepareBeam(images[AckOriginalReplayNames.Facet], dependencies);
            worker = owner.Modules.PrepareBeam(images[AckOriginalReplayNames.Worker], dependencies);
            PreparedBeamImage facetImage = facet, workerImage = worker;
            await owner.InitializeModulesAsync(registry =>
            {
                Require(registry.PublishPreparedBeam([facetImage, workerImage]).Status == BeamPublicationStatus.Published);
                Require(facetImage.NativePrimitiveExports.Count == AckOriginalReplayNames.NativeCount
                    && AckOriginalReplayNames.NativeSignatures.All(signature => facetImage.NativePrimitiveExports.Contains(signature)));
                Require(registry.Exports.Count(export => export.Module == facetImage.Name) == AckOriginalReplayNames.FacetExports);
                foreach (var image in new[] { facetImage, workerImage })
                    foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                        Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
            });
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;
            foreach (var route in AckOriginalReplayNames.Routes)
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        AckOriginalReplayNames.Module, route.Function));
                    BitString encoded = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        AckOriginalReplayNames.Encode,
                        value,
                        Term.List(Term.Tuple(Term.A(AckOriginalReplayNames.MinorVersion), Term.I(AckOriginalReplayNames.MinorVersionValue)))
                    ));
                    File.WriteAllBytes(Path.Combine(output, route.File), encoded.ToArray());
                    captured.Add(route.File);
                }
                catch (Exception error)
                {
                    errors.Add(route.File + Environment.NewLine + error);
                }
        }
        catch (Exception error)
        {
            errors.Add(AckOriginalReplayNames.Preparation + Environment.NewLine + error);
        }
        finally
        {
            try
            {
                if (actor is not null) await actor.DisposeAsync();
            }
            catch (Exception error)
            {
                errors.Add(AckOriginalReplayNames.ActorCleanup + Environment.NewLine + error);
            }
            try
            {
                if (runtime is not null) await runtime.DisposeAsync();
            }
            catch (Exception error)
            {
                errors.Add(AckOriginalReplayNames.RuntimeCleanup + Environment.NewLine + error);
            }
            try
            {
                if (worker is not null) await worker.DisposeAsync();
            }
            catch (Exception error)
            {
                errors.Add(AckOriginalReplayNames.WorkerCleanup + Environment.NewLine + error);
            }
            try
            {
                if (facet is not null) await facet.DisposeAsync();
            }
            catch (Exception error)
            {
                errors.Add(AckOriginalReplayNames.FacetCleanup + Environment.NewLine + error);
            }
        }
        File.WriteAllText(
            Path.Combine(output, AckOriginalReplayNames.Receipt),
            JsonSerializer.Serialize(
                new
                {
                    Passed = errors.Count == 0 && captured.Count == AckOriginalReplayNames.RouteCount,
                    Profile = profile,
                    ManagedInputSha256 = inputSeal,
                    Captured = captured,
                    Errors = errors,
                    WholeValueRows = AckOriginalReplayNames.Rows,
                    StackProfileCount = AckOriginalReplayNames.StackProfiles,
                    WholeOutcomeRows = AckOriginalReplayNames.WholeRows,
                    Projection = false,
                    HistoricalExpectationsChanged = false,
                    ComparisonPerformedByCollector = true
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );
        Require(errors.Count == 0 && captured.Count == AckOriginalReplayNames.RouteCount);
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(AckOriginalReplayNames.Failure);
    }
}
