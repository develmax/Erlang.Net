using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class InternalTraceOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(InternalTraceOriginalNames.Output,
            System.Guid.NewGuid().ToString(InternalTraceOriginalNames.Guid)));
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
                RuntimeBootstrapInternalTrace425.Register(owner, registry);
            });
            var declared = new BeamDependencySelection([InternalTraceOriginalNames.Runtime, InternalTraceOriginalNames.File, InternalTraceOriginalNames.Internal]);
            await PreparedBeamFixtureImages.PrepareAndPublishAsync(
                owner,
                [InternalTraceOriginalAccess.Resource(InternalTraceOriginalNames.FacetBeam), InternalTraceOriginalAccess.Resource(InternalTraceOriginalNames.WorkerBeam)],
                declared,
                (registry, images) =>
                {
                    PreparedBeamImage facet = images[0];
                    PreparedBeamImage worker = images[1];
                    InternalTraceOriginalAccess.Require(facet.Name == InternalTraceOriginalNames.Internal
                        && facet.NativePrimitiveExports.Count == InternalTraceOriginalNames.NativeCount
                        && InternalTraceOriginalNames.NativeSignatures.All(signature => facet.NativePrimitiveExports.Contains(signature)));
                    InternalTraceOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            InternalTraceOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                    InternalTraceOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == InternalTraceOriginalNames.FacetExports);
                }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        InternalTraceOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        InternalTraceOriginalNames.Runtime,
                        InternalTraceOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, InternalTraceOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, InternalTraceOriginalNames.Actual + file + InternalTraceOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(InternalTraceOriginalNames.Run, InternalTraceOriginalNames.Values);
            await Capture(InternalTraceOriginalNames.Stacks, InternalTraceOriginalNames.StackValues);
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
        foreach (string file in new[] { InternalTraceOriginalNames.Values, InternalTraceOriginalNames.StackValues })
        {
            byte[] bytes = InternalTraceOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, InternalTraceOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, InternalTraceOriginalNames.Expected + file + InternalTraceOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == InternalTraceOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    InternalTraceOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    InternalTraceOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, InternalTraceOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = InternalTraceOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OriginalCompiledWorkerUnchanged = true,
                SourceDerivedSevenStubFacet = true,
                ActualSourceOwnershipChecked = true,
                ExpectedSessionResourcePredicatesUnchanged = true,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        InternalTraceOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == InternalTraceOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
