using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class ResourceBootEagerImages
{
    internal static async Task Prepare(
        ProcessRuntime runtime,
        JsonElement plan,
        string[] dependencies,
        string directory
    )
    {
        string stockPath = plan.GetProperty("StockPlanPath").GetString()!;
        StandardBootOriginalAccess.Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(stockPath))) == ResourceBootWorkerNames.StockPlanSha256
            && plan.GetProperty("StockPlanSha256").GetString() == ResourceBootWorkerNames.StockPlanSha256);
        using var stock = JsonDocument.Parse(File.ReadAllBytes(stockPath));
        var sourceRows = stock.RootElement.GetProperty("OriginalLibraries").EnumerateArray().ToDictionary(row => row.GetProperty("Module").GetString()!, StringComparer.Ordinal);
        string[] selected = stock.RootElement.GetProperty("Jobs").EnumerateArray().Single(job => job.GetProperty("Job").GetString() == "portable-errors")
            .GetProperty("LibraryModules").EnumerateArray().Select(value => value.GetString()!).ToArray();
        var images = JsonSerializer.Deserialize<ManagedBatchImage[]>(plan.GetProperty("EagerImages").GetRawText())!;
        StandardBootOriginalAccess.Require(images.Length == ResourceBootWorkerNames.StockImageCount
            && images.Select(image => image.Module).Distinct(StringComparer.Ordinal).Count() == images.Length);
        StandardBootOriginalAccess.Require(selected.ToHashSet(StringComparer.Ordinal).SetEquals(images.Select(image => image.Module)));
        foreach (var image in images)
            StandardBootOriginalAccess.Require(sourceRows[image.Module].GetProperty("Sha256").GetString() == image.Sha256
                && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(image.Path))) == image.Sha256);
        await runtime.InitializeModulesAsync(registry =>
        {
            var publication = new List<PreparedBeamImage>();
            var failures = new List<Exception>();
            var diagnostics = new List<object>();
            var preparedRows = new List<object>();
            foreach (var image in images)
            {
                try
                {
                    // This is the same source-owner equality gate and preparation
                    // as ManagedContractBatch before its successful original boot.
                    PreparedBeamImage prepared = registry.PrepareBeam(File.ReadAllBytes(image.Path), new BeamDependencySelection(dependencies));
                    StandardBootOriginalAccess.Require(prepared.Name == image.Module && prepared.OriginalBeamSha256 == image.Sha256);
                    object? existing = registry.SourceOwner(image.Module, ResourceBootValidationNames.ModuleInfo, 0);
                    if (existing is PreparedBeamImage original)
                    {
                        StandardBootOriginalAccess.Require(original.OriginalBeamSha256 == image.Sha256
                            && original.NativeMd5.Equals(prepared.NativeMd5)
                            && original.Attributes.Equals(prepared.Attributes)
                            && original.Compilation.Equals(prepared.Compilation)
                            && original.AttributeProvenance == prepared.AttributeProvenance
                            && original.CompilationProvenance == prepared.CompilationProvenance);
                    }
                    else publication.Add(prepared);
                    preparedRows.Add(new { image.Module, image.Path, image.Sha256, prepared.HasOnLoad, AlreadyPublished = existing is PreparedBeamImage });
                }
                catch (Exception error)
                {
                    diagnostics.Add(new { image.Module, image.Path, image.Sha256, Error = error.ToString() });
                    failures.Add(new InvalidOperationException(ResourceBootWorkerNames.PrepareFailure + image.Module, error));
                }
            }
            File.WriteAllText(
                Path.Combine(directory, ResourceBootWorkerNames.Preparation),
                JsonSerializer.Serialize(new { Images = preparedRows, Failures = diagnostics })
            );
            if (failures.Count != 0) throw new AggregateException(failures);
            // Successful 520 boot publishes all ordinary images before boot and
            // defers the crypto on_load until AFTER boot. Do not run crypto here.
            string[] deferred = publication.Where(image => image.HasOnLoad).Select(image => image.Name).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            string[] admitted = plan.GetProperty("DeferredOnLoad").EnumerateArray().Select(value => value.GetString()!).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            StandardBootOriginalAccess.Require(deferred.SequenceEqual(admitted));
            PreparedBeamImage[] ordinary = publication.Where(image => !image.HasOnLoad).ToArray();
            if (ordinary.Length != 0)
                StandardBootOriginalAccess.Require(registry.PublishPreparedBeam(ordinary).Status == BeamPublicationStatus.Published);
            foreach (var image in images.Where(image => !admitted.Contains(image.Module, StringComparer.Ordinal)))
            {
                StandardBootOriginalAccess.Require(registry.SourceOwner(image.Module, ResourceBootValidationNames.ModuleInfo, 0) is PreparedBeamImage owner && owner.OriginalBeamSha256 == image.Sha256);
                foreach (var export in registry.Exports.Where(export => export.Module == image.Module))
                    StandardBootOriginalAccess.Require(registry.SourceOwner(export.Module, export.Function, export.Arity) is PreparedBeamImage original && original.OriginalBeamSha256 == image.Sha256);
            }
        });
    }
}
