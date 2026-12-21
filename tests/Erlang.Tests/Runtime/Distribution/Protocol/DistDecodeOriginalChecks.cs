using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DistDecodeOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DistDecodeOriginalNames.Output,
            System.Guid.NewGuid().ToString(DistDecodeOriginalNames.Guid)));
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
                    RuntimeBootstrapDistDecode423.Register(owner, registry);
                });
                var declared = new BeamDependencySelection([DistDecodeOriginalNames.Runtime, DistDecodeOriginalNames.File, DistDecodeOriginalNames.Internal]);
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(DistDecodeOriginalAccess.Resource(DistDecodeOriginalNames.FacetBeam), declared));
                DistDecodeOriginalAccess.Require(facet.Name == DistDecodeOriginalNames.Internal && facet.NativePrimitiveExports.Count == 1
                    && facet.NativePrimitiveExports.Single().Name == DistDecodeOriginalNames.Function && facet.NativePrimitiveExports.Single().Arity == 2);
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(DistDecodeOriginalAccess.Resource(DistDecodeOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    DistDecodeOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    DistDecodeOriginalAccess.Require(registry.Exports.Count(export => export.Module == DistDecodeOriginalNames.Internal) == 3);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            DistDecodeOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        DistDecodeOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DistDecodeOriginalNames.Runtime,
                        DistDecodeOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DistDecodeOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DistDecodeOriginalNames.Actual + file + DistDecodeOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DistDecodeOriginalNames.Run, DistDecodeOriginalNames.Values);
            await Capture(DistDecodeOriginalNames.Stacks, DistDecodeOriginalNames.StackValues);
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
        foreach (string file in new[] { DistDecodeOriginalNames.Values, DistDecodeOriginalNames.StackValues })
        {
            byte[] bytes = DistDecodeOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DistDecodeOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DistDecodeOriginalNames.Expected + file + DistDecodeOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DistDecodeOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DistDecodeOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DistDecodeOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, DistDecodeOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DistDecodeOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedPartialDebug = true,
                WholeOriginalDebugClaim = false,
                PhysicalNumericEqualityClaim = false,
                OwnLocalStatePredicatesFromSameWorker = true,
                PriorFailedOriginal216RetainedNotCreditedAsRawEquality = true,
                NativeVmFacetPa = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DistDecodeOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == DistDecodeOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
