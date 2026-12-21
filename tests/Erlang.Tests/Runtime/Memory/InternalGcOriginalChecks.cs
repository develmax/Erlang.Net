using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class InternalGcOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(InternalGcOriginalNames.Output,
            System.Guid.NewGuid().ToString(InternalGcOriginalNames.Guid)));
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
                    RuntimeBootstrapInternalGarbageCollection428.Register(owner, registry);
                });
                var declared = new BeamDependencySelection([InternalGcOriginalNames.Runtime, InternalGcOriginalNames.File, InternalGcOriginalNames.Internal]);
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(InternalGcOriginalAccess.Resource(InternalGcOriginalNames.FacetBeam), declared));
                InternalGcOriginalAccess.Require(facet.Name == InternalGcOriginalNames.Internal
                    && facet.NativePrimitiveExports.Count == InternalGcOriginalNames.NativeCount
                    && InternalGcOriginalNames.NativeSignatures.All(signature => facet.NativePrimitiveExports.Contains(signature)));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(InternalGcOriginalAccess.Resource(InternalGcOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    InternalGcOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            InternalGcOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                    InternalGcOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == InternalGcOriginalNames.FacetExports);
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
                        InternalGcOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        InternalGcOriginalNames.Runtime,
                        InternalGcOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, InternalGcOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, InternalGcOriginalNames.Actual + file + InternalGcOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(InternalGcOriginalNames.Run, InternalGcOriginalNames.Values);
            await Capture(InternalGcOriginalNames.Stacks, InternalGcOriginalNames.StackValues);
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
        foreach (string file in new[] { InternalGcOriginalNames.Values, InternalGcOriginalNames.StackValues })
        {
            byte[] bytes = InternalGcOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, InternalGcOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, InternalGcOriginalNames.Expected + file + InternalGcOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == InternalGcOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    InternalGcOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    InternalGcOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, InternalGcOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = InternalGcOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OriginalCompiledWorkerUnchanged = true,
                SourceDerivedOneStubFacet = true,
                ActualSourceOwnershipChecked = true,
                RealGcBackendNotPhysicalErlangHeapClaim = true,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        InternalGcOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == InternalGcOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
