using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class EtsCompressedOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(EtsCompressedOriginalNames.Output,
            System.Guid.NewGuid().ToString(EtsCompressedOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        var ownRaw = new Dictionary<string, bool>();
        var ownOrdinals = new Dictionary<string, Dictionary<string, int>>();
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
                var declared = new BeamDependencySelection([EtsCompressedOriginalNames.Ets,
                                EtsCompressedOriginalNames.Runtime, EtsCompressedOriginalNames.Subject, EtsCompressedOriginalNames.Module]);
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
                    EtsCompressedOriginalAccess.Resource(EtsCompressedOriginalNames.WorkerBeam), declared));
                PreparedBeamImage observer = scope.Prepare(() => registry.PrepareBeam(
                    EtsCompressedOriginalAccess.Resource(EtsCompressedOriginalNames.ObserverBeam), declared));

                return _ =>
                {
                    EtsCompressedOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker, observer]).Status == BeamPublicationStatus.Published);
                    EtsInfoOriginalPreparation.AssertPublished(registry, facet);
                    foreach (var image in new[] { worker, observer })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            EtsCompressedOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        EtsCompressedOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        EtsCompressedOriginalNames.Runtime,
                        EtsCompressedOriginalNames.Encode,
                        value
                    ));
                    Term originalExpected = OwnedFunctionOriginalTerms.Decode(EtsCompressedOriginalAccess.Resource(file));
                    var ownExpected = await caller.InvokeAsync(_ => Task.FromResult(AtomMapWireExpected.Encode(originalExpected)));
                    ownRaw[file] = ownExpected.Bytes.AsSpan().SequenceEqual(wire.ToArray());
                    ownOrdinals[file] = ownExpected.Indices;
                    File.WriteAllBytes(Path.Combine(output, AtomMapWireNames.OwnPrefix + file), ownExpected.Bytes);
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, EtsCompressedOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, EtsCompressedOriginalNames.Actual + file + EtsCompressedOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(EtsCompressedOriginalNames.Run, EtsCompressedOriginalNames.Values);
            await Capture(EtsCompressedOriginalNames.Stacks, EtsCompressedOriginalNames.StackValues);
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
        foreach (string file in new[] { EtsCompressedOriginalNames.Values, EtsCompressedOriginalNames.StackValues })
        {
            byte[] bytes = EtsCompressedOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, EtsCompressedOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, EtsCompressedOriginalNames.Expected + file + EtsCompressedOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == EtsCompressedOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    EtsCompressedOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    EtsCompressedOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, EtsCompressedOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = EtsCompressedOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                OwnAtomOrdinalWholeRawEtf = ownRaw,
                OwnAtomOrdinals = ownOrdinals,
                OriginalRawMapOrderDifferencesRetained = true,
                Errors = errors,
                Differences = differences,
                SourceDerivedFiftyOneNativeFacet = true,
                WholeOriginalEts51Claim = false,
                OwnPidArgumentSourcePredicate = false,
                PriorNativePidRawDifferencesRetained = false,
                MatchedWorkerArity = 2,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        EtsCompressedOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == EtsCompressedOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && ownRaw.Count >= raw.Count && ownRaw.Values.All(value => value));
    }
}
