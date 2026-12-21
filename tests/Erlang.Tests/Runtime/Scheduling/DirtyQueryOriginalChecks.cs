using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DirtyQueryOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DirtyQueryOriginalNames.Output,
            System.Guid.NewGuid().ToString(DirtyQueryOriginalNames.Guid)));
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
                    RuntimeBootstrapDirtyQuery423.Register(owner, registry);
                });
                var declared = new BeamDependencySelection([DirtyQueryOriginalNames.Runtime, DirtyQueryOriginalNames.File, DirtyQueryOriginalNames.Internal]);
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(DirtyQueryOriginalAccess.Resource(DirtyQueryOriginalNames.FacetBeam), declared));
                DirtyQueryOriginalAccess.Require(facet.Name == DirtyQueryOriginalNames.Internal && facet.NativePrimitiveExports.Count == 1
                    && facet.NativePrimitiveExports.Single().Name == DirtyQueryOriginalNames.Function && facet.NativePrimitiveExports.Single().Arity == 1);
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(DirtyQueryOriginalAccess.Resource(DirtyQueryOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    DirtyQueryOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    DirtyQueryOriginalAccess.Require(registry.Exports.Count(export => export.Module == DirtyQueryOriginalNames.Internal) == 3);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            DirtyQueryOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        DirtyQueryOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DirtyQueryOriginalNames.Runtime,
                        DirtyQueryOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DirtyQueryOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DirtyQueryOriginalNames.Actual + file + DirtyQueryOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DirtyQueryOriginalNames.Run, DirtyQueryOriginalNames.Values);
            await Capture(DirtyQueryOriginalNames.Stacks, DirtyQueryOriginalNames.StackValues);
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
        foreach (string file in new[] { DirtyQueryOriginalNames.Values, DirtyQueryOriginalNames.StackValues })
        {
            byte[] bytes = DirtyQueryOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DirtyQueryOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DirtyQueryOriginalNames.Expected + file + DirtyQueryOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DirtyQueryOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DirtyQueryOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DirtyQueryOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, DirtyQueryOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DirtyQueryOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedPartialInternal = true,
                WholeOriginalInternalClaim = false,
                PhysicalNumericEqualityClaim = false,
                OriginalFailedReceiptPreserved = true,
                AcceptedPassiveGateSuccessor = true,
                ActualRunningStateComparedBySeparateHostControls = true,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DirtyQueryOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == DirtyQueryOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
