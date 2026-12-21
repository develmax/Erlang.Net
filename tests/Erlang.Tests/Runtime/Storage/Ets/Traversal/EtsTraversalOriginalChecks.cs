using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class EtsTraversalOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(EtsTraversalOriginalNames.Output,
            System.Guid.NewGuid().ToString(EtsTraversalOriginalNames.Guid)));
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
                    {
                        RuntimeNativePrimitiveProviders.Register(owner, registry, RuntimeNativePrimitives.EtsStorageCore);
                    }
                    {
                        EtsTraversalOriginalPreparation.Register171(owner, registry);
                    }
                });
                PreparedBeamImage facet = EtsTraversalOriginalPreparation.Prepare171(owner, registry, scope);
                var declared = new BeamDependencySelection([EtsTraversalOriginalNames.Ets,
                                EtsTraversalOriginalNames.Runtime, EtsTraversalOriginalNames.Lists, EtsTraversalOriginalNames.File]);
                PreparedBeamImage lists = scope.Prepare(() => registry.PrepareBeam(
                    EtsTraversalOriginalAccess.Resource(EtsTraversalOriginalNames.ListsBeam), declared));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(
                    EtsTraversalOriginalAccess.Resource(EtsTraversalOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    EtsTraversalOriginalAccess.Require(registry.PublishPreparedBeam([facet, lists, worker]).Status == BeamPublicationStatus.Published);
                    EtsTraversalOriginalPreparation.AssertPublished(registry, facet);
                    foreach (var image in new[] { lists, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            EtsTraversalOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        EtsTraversalOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        EtsTraversalOriginalNames.Runtime,
                        EtsTraversalOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, EtsTraversalOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, EtsTraversalOriginalNames.Actual + file + EtsTraversalOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(EtsTraversalOriginalNames.Run, EtsTraversalOriginalNames.Values);
            await Capture(EtsTraversalOriginalNames.Stacks, EtsTraversalOriginalNames.StackValues);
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
        foreach (string file in new[] { EtsTraversalOriginalNames.Values, EtsTraversalOriginalNames.StackValues })
        {
            byte[] bytes = EtsTraversalOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, EtsTraversalOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, EtsTraversalOriginalNames.Expected + file + EtsTraversalOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == EtsTraversalOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    EtsTraversalOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    EtsTraversalOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, EtsTraversalOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = EtsTraversalOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedPartialEts = true,
                WholeOriginalEts51Claim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        EtsTraversalOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == EtsTraversalOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
