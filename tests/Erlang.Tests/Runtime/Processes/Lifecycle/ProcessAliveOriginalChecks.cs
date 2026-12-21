using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class ProcessAliveOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(ProcessAliveOriginalNames.Output,
            System.Guid.NewGuid().ToString(ProcessAliveOriginalNames.Guid)));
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
                        RuntimeBootstrapProcessAlive425.Register(owner, registry);
                    }
                    {
                        RuntimeBootstrapAtomics.Register(owner, registry);
                    }
                });
                var declared = new BeamDependencySelection(new[] { ProcessAliveOriginalNames.Runtime, ProcessAliveOriginalNames.File, ProcessAliveOriginalNames.Internal }.Concat(ProcessAliveOriginalNames.Helpers));
                var helpers = ProcessAliveOriginalNames.Helpers.Select(module => scope.Prepare(() => registry.PrepareBeam(AtomicsHostAccess.Resource(module + ".beam"), declared))).ToArray();
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(ProcessAliveOriginalAccess.Resource(ProcessAliveOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    ProcessAliveOriginalAccess.Require(registry.PublishPreparedBeam(helpers.Append(worker).ToArray()).Status == BeamPublicationStatus.Published);
                    foreach (var image in helpers.Append(worker))
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            ProcessAliveOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        ProcessAliveOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        ProcessAliveOriginalNames.Runtime,
                        ProcessAliveOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, ProcessAliveOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, ProcessAliveOriginalNames.Actual + file + ProcessAliveOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(ProcessAliveOriginalNames.Run, ProcessAliveOriginalNames.Values);
            await Capture(ProcessAliveOriginalNames.Stacks, ProcessAliveOriginalNames.StackValues);
            await Capture(ProcessAliveOriginalNames.Own, ProcessAliveOriginalNames.OwnValues);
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
        foreach (string file in new[] { ProcessAliveOriginalNames.Values, ProcessAliveOriginalNames.StackValues })
        {
            byte[] bytes = ProcessAliveOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, ProcessAliveOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, ProcessAliveOriginalNames.Expected + file + ProcessAliveOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == ProcessAliveOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    ProcessAliveOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    ProcessAliveOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        bool ownState = false;
        try
        {
            byte[] expectedOwn = ProcessAliveOriginalAccess.Resource(ProcessAliveOriginalNames.OwnValues);
            File.WriteAllBytes(Path.Combine(output, ProcessAliveOriginalNames.Expected + ProcessAliveOriginalNames.OwnValues), expectedOwn);
            Term sourceOwn = OwnedFunctionOriginalTerms.Decode(expectedOwn);
            File.WriteAllText(
                Path.Combine(output, ProcessAliveOriginalNames.Expected + ProcessAliveOriginalNames.OwnValues + ProcessAliveOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(sourceOwn))
            );
            ProcessAliveOriginalOwnState.Check(sourceOwn);
            ProcessAliveOriginalOwnState.Check(captured[ProcessAliveOriginalNames.OwnValues].Term);
            ownState = true;
        }
        catch (Exception error)
        {
            errors.Add(new { OwnStateProtocol = error.ToString() });
        }
        File.WriteAllText(
            Path.Combine(output, ProcessAliveOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = ProcessAliveOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OrderedProcessSignals = true,
                OwnStateProtocol = ownState,
                OwnStateRows = 4,
                RawOwnStateRetained = true,
                OwnStateRawCrossVmEquality = false,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        ProcessAliveOriginalAccess.Require(ownState && errors.Count == 0 && differences.Count == 0
            && examined == ProcessAliveOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
