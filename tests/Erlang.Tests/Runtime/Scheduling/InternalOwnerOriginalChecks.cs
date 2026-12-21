using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class InternalOwnerOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(InternalOwnerOriginalNames.Output,
            System.Guid.NewGuid().ToString(InternalOwnerOriginalNames.Guid)));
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
                    RuntimeNativePrimitiveProviders.Register(owner, registry, RuntimeNativePrimitives.PersistentTermCore);
                });
                PreparedBeamImage facet = InternalOwnerOriginalPreparation.Prepare171(owner, registry, scope);
                var declared = new BeamDependencySelection([InternalOwnerOriginalNames.Internal,
                                InternalOwnerOriginalNames.Runtime, InternalOwnerOriginalNames.Persistent, InternalOwnerOriginalNames.File, InternalOwnerOriginalNames.Module]);
                PreparedBeamImage library = scope.Prepare(() => registry.PrepareBeam(
                    InternalOwnerOriginalAccess.Resource(InternalOwnerOriginalNames.PersistentBeam), declared));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(
                    InternalOwnerOriginalAccess.Resource(InternalOwnerOriginalNames.WorkerBeam), declared));
                InternalOwnerOriginalAccess.Require(library.NativePrimitiveExports.Count == 7);

                return _ =>
                {
                    InternalOwnerOriginalAccess.Require(registry.PublishPreparedBeam([facet, library, worker]).Status == BeamPublicationStatus.Published);
                    InternalOwnerOriginalPreparation.AssertPublished(registry, facet);
                    foreach (var image in new[] { library, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            InternalOwnerOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        InternalOwnerOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        InternalOwnerOriginalNames.Runtime,
                        InternalOwnerOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, InternalOwnerOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, InternalOwnerOriginalNames.Actual + file + InternalOwnerOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(InternalOwnerOriginalNames.Run, InternalOwnerOriginalNames.Values);
            await Capture(InternalOwnerOriginalNames.Stacks, InternalOwnerOriginalNames.StackValues);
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
        foreach (string file in new[] { InternalOwnerOriginalNames.Values, InternalOwnerOriginalNames.StackValues })
        {
            byte[] bytes = InternalOwnerOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, InternalOwnerOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, InternalOwnerOriginalNames.Expected + file + InternalOwnerOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == InternalOwnerOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    InternalOwnerOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    InternalOwnerOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, InternalOwnerOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = InternalOwnerOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedPartialInternal = true,
                WholeOriginalInternal71Claim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        InternalOwnerOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == InternalOwnerOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
