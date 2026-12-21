using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class EtsCounterHintsOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(EtsCounterHintsOriginalNames.Output,
            System.Guid.NewGuid().ToString(EtsCounterHintsOriginalNames.Guid)));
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
                var declared = new BeamDependencySelection([EtsCounterHintsOriginalNames.Ets,
                                EtsCounterHintsOriginalNames.Runtime, EtsCounterHintsOriginalNames.Subject, EtsCounterHintsOriginalNames.Module]);
                await owner.InitializeModulesAsync(_ =>
                {
                    {
                        RuntimeNativePrimitiveProviders.Register(owner, registry, RuntimeNativePrimitives.EtsStorageCore);
                    }
                    {
                        EtsInfoOriginalPreparation.Register171(owner, registry);
                    }
                });
                PreparedBeamImage facet = EtsInfoOriginalPreparation.Prepare171(owner, registry, scope);
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(
                    EtsCounterHintsOriginalAccess.Resource(EtsCounterHintsOriginalNames.WorkerBeam), declared));
                PreparedBeamImage observer = scope.Prepare(() => registry.PrepareBeam(
                    EtsCounterHintsOriginalAccess.Resource(EtsCounterHintsOriginalNames.ObserverBeam), declared));

                return _ =>
                {
                    EtsCounterHintsOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker, observer]).Status == BeamPublicationStatus.Published);
                    EtsInfoOriginalPreparation.AssertPublished(registry, facet);
                    foreach (var image in new[] { worker, observer })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            EtsCounterHintsOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        EtsCounterHintsOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        EtsCounterHintsOriginalNames.Runtime,
                        EtsCounterHintsOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, EtsCounterHintsOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, EtsCounterHintsOriginalNames.Actual + file + EtsCounterHintsOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(EtsCounterHintsOriginalNames.Run, EtsCounterHintsOriginalNames.Values);
            await Capture(EtsCounterHintsOriginalNames.Stacks, EtsCounterHintsOriginalNames.StackValues);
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
        foreach (string file in new[] { EtsCounterHintsOriginalNames.Values, EtsCounterHintsOriginalNames.StackValues })
        {
            byte[] bytes = EtsCounterHintsOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, EtsCounterHintsOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, EtsCounterHintsOriginalNames.Expected + file + EtsCounterHintsOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == EtsCounterHintsOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    EtsCounterHintsOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    EtsCounterHintsOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, EtsCounterHintsOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = EtsCounterHintsOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedFiftyOneNativeFacet = true,
                WholeOriginalEts51Claim = false,
                OwnPidArgumentSourcePredicate = true,
                PriorNativePidRawDifferencesRetained = true,
                MatchedWorkerArity = 2,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        EtsCounterHintsOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == EtsCounterHintsOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
