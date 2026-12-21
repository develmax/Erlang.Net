using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class SpawnMonitorOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(SpawnMonitorOriginalNames.Output,
            System.Guid.NewGuid().ToString(SpawnMonitorOriginalNames.Guid)));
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
                RuntimeBootstrapDistributionProfile429.Register(owner, registry);
                RuntimeBootstrapDistChannel429.Register(owner, registry);
                RuntimeBootstrapDistSpawn430.Register(owner, registry);
            });
            var declared = new BeamDependencySelection([SpawnMonitorOriginalNames.Runtime, SpawnMonitorOriginalNames.File, SpawnMonitorOriginalNames.Internal]);
            await PreparedBeamFixtureImages.PrepareAndPublishAsync(
                owner,
                [SpawnMonitorOriginalAccess.Resource(SpawnMonitorOriginalNames.FacetBeam), SpawnMonitorOriginalAccess.Resource(SpawnMonitorOriginalNames.WorkerBeam)],
                declared,
                (registry, images) =>
                {
                    PreparedBeamImage facet = images[0];
                    PreparedBeamImage worker = images[1];
                    SpawnMonitorOriginalAccess.Require(facet.Name == SpawnMonitorOriginalNames.Internal
                        && facet.NativePrimitiveExports.Count == SpawnMonitorOriginalNames.NativeCount
                        && SpawnMonitorOriginalNames.NativeSignatures.All(signature => facet.NativePrimitiveExports.Contains(signature)));
                    SpawnMonitorOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            SpawnMonitorOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                    SpawnMonitorOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == SpawnMonitorOriginalNames.FacetExports);
                }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        SpawnMonitorOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        SpawnMonitorOriginalNames.Runtime,
                        SpawnMonitorOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, SpawnMonitorOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, SpawnMonitorOriginalNames.Actual + file + SpawnMonitorOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(SpawnMonitorOriginalNames.Run, SpawnMonitorOriginalNames.Values);
            await Capture(SpawnMonitorOriginalNames.Stacks, SpawnMonitorOriginalNames.StackValues);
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
        foreach (string file in new[] { SpawnMonitorOriginalNames.Values, SpawnMonitorOriginalNames.StackValues })
        {
            byte[] bytes = SpawnMonitorOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, SpawnMonitorOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, SpawnMonitorOriginalNames.Expected + file + SpawnMonitorOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == SpawnMonitorOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    SpawnMonitorOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    SpawnMonitorOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, SpawnMonitorOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = SpawnMonitorOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OriginalCompiledWorkerUnchanged = true,
                SourceDerivedThreeStubFacet = true,
                ActualSourceOwnershipChecked = true,
                ActualNativeSpawnMonitorMissingFlagsProtocol = true,
                SourceOwnProtocolPredicates = true,
                ConnectedOrPendingSuccessOriginalClaim = false,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        SpawnMonitorOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == SpawnMonitorOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
