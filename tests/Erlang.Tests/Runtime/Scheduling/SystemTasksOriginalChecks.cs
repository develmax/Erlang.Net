using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class SystemTasksOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(SystemTasksOriginalNames.Output,
            System.Guid.NewGuid().ToString(SystemTasksOriginalNames.Guid)));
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
                    RuntimeBootstrapInternalSystemTasks428.Register(owner, registry);
                });
                var declared = new BeamDependencySelection([SystemTasksOriginalNames.Runtime, SystemTasksOriginalNames.File, SystemTasksOriginalNames.Internal]);
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(SystemTasksOriginalAccess.Resource(SystemTasksOriginalNames.FacetBeam), declared));
                SystemTasksOriginalAccess.Require(facet.Name == SystemTasksOriginalNames.Internal
                    && facet.NativePrimitiveExports.Count == SystemTasksOriginalNames.NativeCount
                    && SystemTasksOriginalNames.NativeSignatures.All(signature => facet.NativePrimitiveExports.Contains(signature)));
                PreparedBeamImage handler = scope.Prepare(() => registry.PrepareBeam(SystemTasksOriginalAccess.Resource(SystemTasksOriginalNames.HandlerBeam), declared));
                SystemTasksOriginalAccess.Require(handler.Name == SystemTasksOriginalNames.HandlerModule && handler.NativePrimitiveExports.Count == 0);
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(SystemTasksOriginalAccess.Resource(SystemTasksOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    SystemTasksOriginalAccess.Require(registry.PublishPreparedBeam([facet, handler, worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { facet, handler, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            SystemTasksOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                    SystemTasksOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == SystemTasksOriginalNames.FacetExports);
                };
            }
            );
            RuntimeBootstrapInternalSystemTasks428.StartOriginalHandlers(owner);
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        SystemTasksOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        SystemTasksOriginalNames.Runtime,
                        SystemTasksOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, SystemTasksOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, SystemTasksOriginalNames.Actual + file + SystemTasksOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(SystemTasksOriginalNames.Run, SystemTasksOriginalNames.Values);
            await Capture(SystemTasksOriginalNames.Stacks, SystemTasksOriginalNames.StackValues);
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
        foreach (string file in new[] { SystemTasksOriginalNames.Values, SystemTasksOriginalNames.StackValues })
        {
            byte[] bytes = SystemTasksOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, SystemTasksOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, SystemTasksOriginalNames.Expected + file + SystemTasksOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == SystemTasksOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    SystemTasksOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    SystemTasksOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, SystemTasksOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = SystemTasksOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OriginalCompiledWorkerUnchanged = true,
                SourceDerivedFiveStubFacet = true,
                ActualSourceOwnershipChecked = true,
                RealSourceHandlersAndSystemTaskBackend = true,
                RoleActorPidRawEqualityClaim = false,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        SystemTasksOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == SystemTasksOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
