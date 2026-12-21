using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class EtsInfoOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(EtsInfoOriginalNames.Output,
            System.Guid.NewGuid().ToString(EtsInfoOriginalNames.Guid)));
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
                    {
                        RuntimeNativePrimitiveProviders.Register(owner, registry, RuntimeNativePrimitives.EtsStorageCore);
                    }
                    {
                        EtsInfoOriginalPreparation.Register171(owner, registry);
                    }
                });
                PreparedBeamImage facet = EtsInfoOriginalPreparation.Prepare171(owner, registry, scope);
                var declared = new BeamDependencySelection([EtsInfoOriginalNames.Ets,
                                EtsInfoOriginalNames.Runtime, EtsInfoOriginalNames.Lists, EtsInfoOriginalNames.File, EtsInfoOriginalNames.Internal]);
                PreparedBeamImage lists = scope.Prepare(() => registry.PrepareBeam(
                    EtsInfoOriginalAccess.Resource(EtsInfoOriginalNames.ListsBeam), declared));
                PreparedBeamImage inspection = scope.Prepare(() => registry.PrepareBeam(EtsInfoOriginalAccess.Resource(EtsInfoOriginalNames.InternalBeam), declared));
                EtsInfoOriginalAccess.Require(inspection.Name == EtsInfoOriginalNames.Internal
                    && inspection.NativePrimitiveExports.Count == EtsInfoOriginalNames.InternalNatives
                    && inspection.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet().SetEquals(EtsInfoOriginalNames.InternalSignatures));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(
                    EtsInfoOriginalAccess.Resource(EtsInfoOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    EtsInfoOriginalAccess.Require(registry.PublishPreparedBeam([facet, lists, inspection, worker]).Status == BeamPublicationStatus.Published);
                    EtsInfoOriginalPreparation.AssertPublished(registry, facet);
                    EtsInfoOriginalAccess.Require(registry.Exports.Count(export => export.Module == EtsInfoOriginalNames.Internal) == EtsInfoOriginalNames.InternalExports);
                    foreach (var image in new[] { lists, inspection, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            EtsInfoOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        EtsInfoOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        EtsInfoOriginalNames.Runtime,
                        EtsInfoOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, EtsInfoOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, EtsInfoOriginalNames.Actual + file + EtsInfoOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(EtsInfoOriginalNames.Run, EtsInfoOriginalNames.Values);
            await Capture(EtsInfoOriginalNames.Stacks, EtsInfoOriginalNames.StackValues);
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
        foreach (string file in new[] { EtsInfoOriginalNames.Values, EtsInfoOriginalNames.StackValues })
        {
            byte[] bytes = EtsInfoOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, EtsInfoOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, EtsInfoOriginalNames.Expected + file + EtsInfoOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == EtsInfoOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    EtsInfoOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    EtsInfoOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, EtsInfoOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = EtsInfoOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedPartialEts = true,
                SourceDerivedPartialInternal = true,
                WholeOriginalInternalClaim = false,
                PhysicalNumericEqualityClaim = false,
                RequestedConcurrencyParityClaim = false,
                WholeOriginalEts51Claim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        EtsInfoOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == EtsInfoOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
