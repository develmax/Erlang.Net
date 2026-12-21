using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class ApplyTailOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(ApplyTailOriginalNames.Output,
            System.Guid.NewGuid().ToString(ApplyTailOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            runtime = new ProcessRuntime();
            ProcessRuntime owner = runtime;
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                owner,
                async (registry, scope) =>
            {
                await owner.InitializeModulesAsync(_ =>
                {
                    RuntimeBootstrapEtsTraversal416.Register(owner, registry);
                });
                var declared = new BeamDependencySelection([ApplyTailOriginalNames.Ets,
                                ApplyTailOriginalNames.Runtime, ApplyTailOriginalNames.File]);
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(
                    ApplyTailOriginalAccess.Resource(ApplyTailOriginalNames.WorkerBeam), declared));
                ApplyTailOriginalAccess.Require(worker.Name == ApplyTailOriginalNames.Module
                    && worker.NativePrimitiveExports.Count == 0);

                return _ =>
                {
                    ApplyTailOriginalAccess.Require(registry.PublishPreparedBeam(worker).Status == BeamPublicationStatus.Published);
                    foreach (var export in registry.Exports.Where(export => export.Module == worker.Name))
                        ApplyTailOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), worker));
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
                        ApplyTailOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        ApplyTailOriginalNames.Runtime,
                        ApplyTailOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, ApplyTailOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, ApplyTailOriginalNames.Actual + file + ApplyTailOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(ApplyTailOriginalNames.Run, ApplyTailOriginalNames.Values);
            await Capture(ApplyTailOriginalNames.Stacks, ApplyTailOriginalNames.StackValues);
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
        foreach (string file in new[] { ApplyTailOriginalNames.Values, ApplyTailOriginalNames.StackValues })
        {
            byte[] bytes = ApplyTailOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, ApplyTailOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, ApplyTailOriginalNames.Expected + file + ApplyTailOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == ApplyTailOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    ApplyTailOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    ApplyTailOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, ApplyTailOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = ApplyTailOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                ActualDynamicApplyAndStaticNativeTail = true,
                CanonicalFiveOnly = true,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        ApplyTailOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == ApplyTailOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
