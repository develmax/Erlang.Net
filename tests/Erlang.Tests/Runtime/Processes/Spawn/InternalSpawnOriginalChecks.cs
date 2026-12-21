using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class InternalSpawnOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(InternalSpawnOriginalNames.Output,
            System.Guid.NewGuid().ToString(InternalSpawnOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = new ProcessRuntime(1);
            ProcessRuntime owner = runtime;
            var declared = new BeamDependencySelection(new[] { InternalSpawnOriginalNames.Runtime, InternalSpawnOriginalNames.File, InternalSpawnOriginalNames.Internal, InternalSpawnOriginalNames.Module });
            await PreparedBeamFixtureImages.PrepareAndPublishAsync(
                owner,
                [InternalSpawnOriginalAccess.Resource(InternalSpawnOriginalNames.FacetBeam), InternalSpawnOriginalAccess.Resource(InternalSpawnOriginalNames.WorkerBeam)],
                declared,
                (registry, images) =>
                {
                    PreparedBeamImage facet = images[0];
                    PreparedBeamImage worker = images[1];
                    InternalSpawnOriginalAccess.Require(registry.PublishPreparedBeam(new[] { facet, worker }).Status == BeamPublicationStatus.Published);
                    InternalSpawnOriginalAccess.Require(facet.NativePrimitiveExports.Count == InternalSpawnOriginalNames.NativeCount
                        && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(InternalSpawnOriginalNames.NativeFunction, 4)));
                    InternalSpawnOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == InternalSpawnOriginalNames.TotalExports);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            InternalSpawnOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        InternalSpawnOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        InternalSpawnOriginalNames.Runtime,
                        InternalSpawnOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, InternalSpawnOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, InternalSpawnOriginalNames.Actual + file + InternalSpawnOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(InternalSpawnOriginalNames.Run, InternalSpawnOriginalNames.Values);
            await Capture(InternalSpawnOriginalNames.Stacks, InternalSpawnOriginalNames.StackValues);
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
        foreach (string file in new[] { InternalSpawnOriginalNames.Values, InternalSpawnOriginalNames.StackValues })
        {
            byte[] bytes = InternalSpawnOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, InternalSpawnOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, InternalSpawnOriginalNames.Expected + file + InternalSpawnOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == InternalSpawnOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    InternalSpawnOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    InternalSpawnOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, InternalSpawnOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = InternalSpawnOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OrderedProcessSignals = true,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        InternalSpawnOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == InternalSpawnOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
