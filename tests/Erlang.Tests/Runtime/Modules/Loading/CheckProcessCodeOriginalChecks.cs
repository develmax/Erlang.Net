using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class CheckProcessCodeOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(CheckProcessCodeOriginalNames.Output,
            System.Guid.NewGuid().ToString(CheckProcessCodeOriginalNames.Guid)));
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
                RuntimeBootstrapCheckProcessCode423.Register(owner, registry);
            });
            var declared = new BeamDependencySelection([CheckProcessCodeOriginalNames.Runtime, CheckProcessCodeOriginalNames.File, CheckProcessCodeOriginalNames.Internal, CheckProcessCodeOriginalNames.Subject, CheckProcessCodeOriginalNames.Module]);
            await PreparedBeamFixtureImages.PrepareAndPublishAsync(
                owner,
                [CheckProcessCodeOriginalAccess.Resource(CheckProcessCodeOriginalNames.WorkerBeam)],
                declared,
                (registry, images) =>
                {
                    PreparedBeamImage worker = images[0];
                    CheckProcessCodeOriginalAccess.Require(registry.PublishPreparedBeam([worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            CheckProcessCodeOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        CheckProcessCodeOriginalNames.Module,
                        function,
                        new BitString(CheckProcessCodeOriginalAccess.Resource(CheckProcessCodeOriginalNames.FirstImage)),
                        new BitString(CheckProcessCodeOriginalAccess.Resource(CheckProcessCodeOriginalNames.SecondImage))
                    ));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        CheckProcessCodeOriginalNames.Runtime,
                        CheckProcessCodeOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, CheckProcessCodeOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, CheckProcessCodeOriginalNames.Actual + file + CheckProcessCodeOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(CheckProcessCodeOriginalNames.Run, CheckProcessCodeOriginalNames.Values);
            await Capture(CheckProcessCodeOriginalNames.Stacks, CheckProcessCodeOriginalNames.StackValues);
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
        foreach (string file in new[] { CheckProcessCodeOriginalNames.Values, CheckProcessCodeOriginalNames.StackValues })
        {
            byte[] bytes = CheckProcessCodeOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, CheckProcessCodeOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, CheckProcessCodeOriginalNames.Expected + file + CheckProcessCodeOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == CheckProcessCodeOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    CheckProcessCodeOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    CheckProcessCodeOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, CheckProcessCodeOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = CheckProcessCodeOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                ActualTwoCompiledHelperVersions = true,
                RealLoadDeletePurgeAndActiveSourceOwnership = true,
                PriorFailedOriginal1Preserved = true,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        CheckProcessCodeOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == CheckProcessCodeOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
