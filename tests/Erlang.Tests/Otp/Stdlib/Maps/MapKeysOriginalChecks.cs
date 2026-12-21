using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class MapKeysOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(MapKeysOriginalNames.Output,
            System.Guid.NewGuid().ToString(MapKeysOriginalNames.Guid)));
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
                    RuntimeBootstrapMapKeys426.Register(owner, registry);
                });
                var declared = new BeamDependencySelection(new[] { MapKeysOriginalNames.Runtime, MapKeysOriginalNames.File, MapKeysOriginalNames.Internal, MapKeysOriginalNames.Debug, MapKeysOriginalNames.Module }.Concat(MapKeysOriginalNames.Helpers));
                var helpers = MapKeysOriginalNames.Helpers.Select(module => scope.Prepare(() => registry.PrepareBeam(AtomicsHostAccess.Resource(module + ".beam"), declared))).ToArray();
                PreparedBeamImage same = scope.Prepare(() => registry.PrepareBeam(DebugSameHostAccess.Beam(), declared));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(MapKeysOriginalAccess.Resource(MapKeysOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    MapKeysOriginalAccess.Require(registry.PublishPreparedBeam(helpers.Append(same).Append(worker).ToArray()).Status == BeamPublicationStatus.Published);
                    foreach (var image in helpers.Append(same).Append(worker))
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            MapKeysOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        MapKeysOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        MapKeysOriginalNames.Runtime,
                        MapKeysOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, MapKeysOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, MapKeysOriginalNames.Actual + file + MapKeysOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(MapKeysOriginalNames.Run, MapKeysOriginalNames.Values);
            await Capture(MapKeysOriginalNames.Stacks, MapKeysOriginalNames.StackValues);
            await Capture(MapKeysOriginalNames.Own, MapKeysOriginalNames.OwnValues);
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
        foreach (string file in new[] { MapKeysOriginalNames.Values, MapKeysOriginalNames.StackValues })
        {
            byte[] bytes = MapKeysOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, MapKeysOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, MapKeysOriginalNames.Expected + file + MapKeysOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == MapKeysOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    MapKeysOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    MapKeysOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        bool ownState = false;
        try
        {
            byte[] expectedOwn = MapKeysOriginalAccess.Resource(MapKeysOriginalNames.OwnValues);
            File.WriteAllBytes(Path.Combine(output, MapKeysOriginalNames.Expected + MapKeysOriginalNames.OwnValues), expectedOwn);
            Term sourceOwn = OwnedFunctionOriginalTerms.Decode(expectedOwn);
            File.WriteAllText(
                Path.Combine(output, MapKeysOriginalNames.Expected + MapKeysOriginalNames.OwnValues + MapKeysOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(sourceOwn))
            );
            MapKeysOriginalOwnState.Check(sourceOwn);
            MapKeysOriginalOwnState.Check(captured[MapKeysOriginalNames.OwnValues].Term);
            ownState = true;
        }
        catch (Exception error)
        {
            errors.Add(new { OwnStateProtocol = error.ToString() });
        }
        File.WriteAllText(
            Path.Combine(output, MapKeysOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = MapKeysOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                ActualOwnedFlatKeyTuple = true,
                OwnStateProtocol = ownState,
                OwnStateRows = 3,
                RawOwnStateRetained = true,
                OwnStateRawCrossVmEquality = false,
                WholeOriginalInternalImageClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        MapKeysOriginalAccess.Require(ownState && errors.Count == 0 && differences.Count == 0
            && examined == MapKeysOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
