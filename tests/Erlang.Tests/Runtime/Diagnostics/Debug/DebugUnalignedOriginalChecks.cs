using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DebugUnalignedOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DebugUnalignedOriginalNames.Output,
            System.Guid.NewGuid().ToString(DebugUnalignedOriginalNames.Guid)));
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
                (registry, scope) =>
            {
                var declared = new BeamDependencySelection([DebugUnalignedOriginalNames.Debug,
                                DebugUnalignedOriginalNames.Runtime, DebugUnalignedOriginalNames.Subject, DebugUnalignedOriginalNames.Module]);
                PreparedBeamImage facet = DebugUnalignedOriginalPreparation.Prepare171(registry, declared, scope);
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(
                    DebugUnalignedOriginalAccess.Resource(DebugUnalignedOriginalNames.WorkerBeam), declared));
                PreparedBeamImage observer = scope.Prepare(() => registry.PrepareBeam(
                    DebugUnalignedOriginalAccess.Resource(DebugUnalignedOriginalNames.ObserverBeam), declared));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    DebugUnalignedOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker, observer]).Status == BeamPublicationStatus.Published);
                    DebugUnalignedOriginalPreparation.AssertPublished(registry, facet);
                    foreach (var image in new[] { worker, observer })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            DebugUnalignedOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        DebugUnalignedOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DebugUnalignedOriginalNames.Runtime,
                        DebugUnalignedOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DebugUnalignedOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DebugUnalignedOriginalNames.Actual + file + DebugUnalignedOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DebugUnalignedOriginalNames.Run, DebugUnalignedOriginalNames.Values);
            await Capture(DebugUnalignedOriginalNames.Stacks, DebugUnalignedOriginalNames.StackValues);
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
        foreach (string file in new[] { DebugUnalignedOriginalNames.Values, DebugUnalignedOriginalNames.StackValues })
        {
            byte[] bytes = DebugUnalignedOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DebugUnalignedOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DebugUnalignedOriginalNames.Expected + file + DebugUnalignedOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DebugUnalignedOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DebugUnalignedOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DebugUnalignedOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, DebugUnalignedOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DebugUnalignedOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedOneNativeFacet = true,
                WholeOriginalDebug20Claim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DebugUnalignedOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == DebugUnalignedOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
