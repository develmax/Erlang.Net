using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DistChannelOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DistChannelOriginalNames.Output,
            System.Guid.NewGuid().ToString(DistChannelOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = new ProcessRuntime(1);
            ProcessRuntime owner = runtime;
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                owner,
                async (registry, scope) =>
            {
                await owner.InitializeModulesAsync(_ =>
                {
                    {
                        RuntimeBootstrapDistributionProfile429.Register(owner, registry);
                    }
                    {
                        RuntimeBootstrapDistChannel429.Register(owner, registry);
                    }
                });
                var declared = new BeamDependencySelection([DistChannelOriginalNames.Runtime, DistChannelOriginalNames.File, DistChannelOriginalNames.Internal]);
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(DistChannelOriginalAccess.Resource(DistChannelOriginalNames.FacetBeam), declared));
                DistChannelOriginalAccess.Require(facet.Name == DistChannelOriginalNames.Internal
                    && facet.NativePrimitiveExports.Count == DistChannelOriginalNames.NativeCount
                    && DistChannelOriginalNames.NativeSignatures.All(signature => facet.NativePrimitiveExports.Contains(signature)));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(DistChannelOriginalAccess.Resource(DistChannelOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    DistChannelOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            DistChannelOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                    DistChannelOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == DistChannelOriginalNames.FacetExports);
                };
            }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        DistChannelOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DistChannelOriginalNames.Runtime,
                        DistChannelOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DistChannelOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DistChannelOriginalNames.Actual + file + DistChannelOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DistChannelOriginalNames.Run, DistChannelOriginalNames.Values);
            await Capture(DistChannelOriginalNames.Stacks, DistChannelOriginalNames.StackValues);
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
        foreach (string file in new[] { DistChannelOriginalNames.Values, DistChannelOriginalNames.StackValues })
        {
            byte[] bytes = DistChannelOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DistChannelOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DistChannelOriginalNames.Expected + file + DistChannelOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DistChannelOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DistChannelOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DistChannelOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, DistChannelOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DistChannelOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OriginalCompiledWorkerUnchanged = true,
                SourceDerivedThreeStubFacet = true,
                ActualSourceOwnershipChecked = true,
                ActualNativePidChannelProtocol = true,
                SourceOwnProtocolPredicates = true,
                PortControllerOrPendingDownClaim = false,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DistChannelOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == DistChannelOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
