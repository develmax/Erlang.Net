using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class InternalSystemCheckOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(InternalSystemCheckOriginalNames.Output,
            System.Guid.NewGuid().ToString(InternalSystemCheckOriginalNames.Guid)));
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
                var declared = new BeamDependencySelection(new[] { InternalSystemCheckOriginalNames.Runtime, InternalSystemCheckOriginalNames.File, InternalSystemCheckOriginalNames.Internal, InternalSystemCheckOriginalNames.Module });
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(InternalSystemCheckOriginalAccess.Resource(InternalSystemCheckOriginalNames.FacetBeam), declared));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(InternalSystemCheckOriginalAccess.Resource(InternalSystemCheckOriginalNames.WorkerBeam), declared));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    InternalSystemCheckOriginalAccess.Require(registry.PublishPreparedBeam(new[] { facet, worker }).Status == BeamPublicationStatus.Published);
                    InternalSystemCheckOriginalAccess.Require(facet.NativePrimitiveExports.Count == InternalSystemCheckOriginalNames.NativeCount
                    && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(InternalSystemCheckOriginalNames.NativeFunction, 1)));
                    InternalSystemCheckOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == InternalSystemCheckOriginalNames.TotalExports);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            InternalSystemCheckOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        InternalSystemCheckOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        InternalSystemCheckOriginalNames.Runtime,
                        InternalSystemCheckOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, InternalSystemCheckOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, InternalSystemCheckOriginalNames.Actual + file + InternalSystemCheckOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(InternalSystemCheckOriginalNames.Run, InternalSystemCheckOriginalNames.Values);
            await Capture(InternalSystemCheckOriginalNames.Stacks, InternalSystemCheckOriginalNames.StackValues);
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
        foreach (string file in new[] { InternalSystemCheckOriginalNames.Values, InternalSystemCheckOriginalNames.StackValues })
        {
            byte[] bytes = InternalSystemCheckOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, InternalSystemCheckOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, InternalSystemCheckOriginalNames.Expected + file + InternalSystemCheckOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == InternalSystemCheckOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    InternalSystemCheckOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    InternalSystemCheckOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, InternalSystemCheckOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = InternalSystemCheckOriginalNames.WholeRows,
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
        InternalSystemCheckOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == InternalSystemCheckOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
