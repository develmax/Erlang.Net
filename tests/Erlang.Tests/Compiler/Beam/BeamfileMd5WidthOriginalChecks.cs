using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class BeamfileMd5WidthOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(BeamfileMd5WidthOriginalNames.Output,
            System.Guid.NewGuid().ToString(BeamfileMd5WidthOriginalNames.Guid)));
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
                    RuntimeBootstrapBeamfileMd5423.Register(owner, registry);
                });
                var declared = new BeamDependencySelection([BeamfileMd5WidthOriginalNames.Runtime, BeamfileMd5WidthOriginalNames.File, BeamfileMd5WidthOriginalNames.Internal]);
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(BeamfileMd5WidthOriginalAccess.Resource(BeamfileMd5WidthOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    BeamfileMd5WidthOriginalAccess.Require(registry.PublishPreparedBeam([worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            BeamfileMd5WidthOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        BeamfileMd5WidthOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        BeamfileMd5WidthOriginalNames.Runtime,
                        BeamfileMd5WidthOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, BeamfileMd5WidthOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, BeamfileMd5WidthOriginalNames.Actual + file + BeamfileMd5WidthOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(BeamfileMd5WidthOriginalNames.Run, BeamfileMd5WidthOriginalNames.Values);
            await Capture(BeamfileMd5WidthOriginalNames.Stacks, BeamfileMd5WidthOriginalNames.StackValues);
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
        foreach (string file in new[] { BeamfileMd5WidthOriginalNames.Values, BeamfileMd5WidthOriginalNames.StackValues })
        {
            byte[] bytes = BeamfileMd5WidthOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, BeamfileMd5WidthOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, BeamfileMd5WidthOriginalNames.Expected + file + BeamfileMd5WidthOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == BeamfileMd5WidthOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    BeamfileMd5WidthOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    BeamfileMd5WidthOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, BeamfileMd5WidthOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = BeamfileMd5WidthOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                RawBeamfileReadIndependentOfRuntimeLinking = true,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        BeamfileMd5WidthOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == BeamfileMd5WidthOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
