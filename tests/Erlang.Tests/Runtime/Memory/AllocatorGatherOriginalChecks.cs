using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class AllocatorGatherOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(AllocatorGatherOriginalNames.Output,
            System.Guid.NewGuid().ToString(AllocatorGatherOriginalNames.Guid)));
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
                (registry, scope) =>
            {
                var declared = new BeamDependencySelection(new[] { AllocatorGatherOriginalNames.Runtime, AllocatorGatherOriginalNames.File, AllocatorGatherOriginalNames.Internal, AllocatorGatherOriginalNames.Module });
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(AllocatorGatherOriginalAccess.Resource(AllocatorGatherOriginalNames.FacetBeam), declared));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(AllocatorGatherOriginalAccess.Resource(AllocatorGatherOriginalNames.WorkerBeam), declared));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    AllocatorGatherOriginalAccess.Require(registry.PublishPreparedBeam(new[] { facet, worker }).Status == BeamPublicationStatus.Published);
                    AllocatorGatherOriginalAccess.Require(facet.NativePrimitiveExports.Count == AllocatorGatherOriginalNames.NativeCount
                    && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(AllocatorGatherOriginalNames.NativeFunction, 1)));
                    AllocatorGatherOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == AllocatorGatherOriginalNames.TotalExports);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            AllocatorGatherOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                });
            }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        AllocatorGatherOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        AllocatorGatherOriginalNames.Runtime,
                        AllocatorGatherOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, AllocatorGatherOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, AllocatorGatherOriginalNames.Actual + file + AllocatorGatherOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(AllocatorGatherOriginalNames.Run, AllocatorGatherOriginalNames.Values);
            await Capture(AllocatorGatherOriginalNames.Stacks, AllocatorGatherOriginalNames.StackValues);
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
        foreach (string file in new[] { AllocatorGatherOriginalNames.Values, AllocatorGatherOriginalNames.StackValues })
        {
            byte[] bytes = AllocatorGatherOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, AllocatorGatherOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, AllocatorGatherOriginalNames.Expected + file + AllocatorGatherOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == AllocatorGatherOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    AllocatorGatherOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    AllocatorGatherOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, AllocatorGatherOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = AllocatorGatherOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OrderedProcessSignals = true,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 6,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        AllocatorGatherOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == AllocatorGatherOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
