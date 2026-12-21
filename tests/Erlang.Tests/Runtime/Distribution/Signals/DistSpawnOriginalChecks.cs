using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DistSpawnOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DistSpawnOriginalNames.Output,
            System.Guid.NewGuid().ToString(DistSpawnOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = new ProcessRuntime(1);
            ProcessRuntime owner = runtime;
            await owner.InitializeModulesAsync(registry =>
            {
                RuntimeBootstrapDistSpawn430.Register(owner, registry);
            });
            var declared = new BeamDependencySelection([DistSpawnOriginalNames.Runtime, DistSpawnOriginalNames.File, DistSpawnOriginalNames.Internal]);
            await PreparedBeamFixtureImages.PrepareAndPublishAsync(
                owner,
                [DistSpawnOriginalAccess.Resource(DistSpawnOriginalNames.FacetBeam), DistSpawnOriginalAccess.Resource(DistSpawnOriginalNames.WorkerBeam)],
                declared,
                (registry, images) =>
                {
                    PreparedBeamImage facet = images[0];
                    PreparedBeamImage worker = images[1];
                    DistSpawnOriginalAccess.Require(facet.Name == DistSpawnOriginalNames.Internal
                        && facet.NativePrimitiveExports.Count == DistSpawnOriginalNames.NativeCount
                        && DistSpawnOriginalNames.NativeSignatures.All(signature => facet.NativePrimitiveExports.Contains(signature)));
                    DistSpawnOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            DistSpawnOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                    DistSpawnOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == DistSpawnOriginalNames.FacetExports);
                }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        DistSpawnOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DistSpawnOriginalNames.Runtime,
                        DistSpawnOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DistSpawnOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DistSpawnOriginalNames.Actual + file + DistSpawnOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DistSpawnOriginalNames.Run, DistSpawnOriginalNames.Values);
            await Capture(DistSpawnOriginalNames.Stacks, DistSpawnOriginalNames.StackValues);
        }
        catch (Exception error)
        {
            errors.Add(new { Preparation = error.ToString() });
        }
        finally
        {
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { ActorCleanup = error.ToString() });
                }
            if (runtime is not null)
                try
                {
                    await runtime.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { RuntimeCleanup = error.ToString() });
                }
        }
        // Decode expectations only after both independent routes and real owner cleanup.
        var differences = new List<object>();
        int examined = 0, equal = 0;
        var whole = new Dictionary<string, bool>();
        var raw = new Dictionary<string, bool>();
        foreach (string file in new[] { DistSpawnOriginalNames.Values, DistSpawnOriginalNames.StackValues })
        {
            byte[] bytes = DistSpawnOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DistSpawnOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DistSpawnOriginalNames.Expected + file + DistSpawnOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DistSpawnOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DistSpawnOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DistSpawnOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, DistSpawnOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DistSpawnOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OriginalCompiledWorkerUnchanged = true,
                SourceDerivedThreeStubFacet = true,
                ActualSourceOwnershipChecked = true,
                ActualNativeDistributionSpawnNotAliveProtocol = true,
                SourceOwnProtocolPredicates = true,
                ConnectedOrPendingSuccessOriginalClaim = false,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DistSpawnOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == DistSpawnOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
