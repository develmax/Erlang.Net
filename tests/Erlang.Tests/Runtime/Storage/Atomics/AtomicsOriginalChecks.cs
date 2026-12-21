using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class AtomicsOriginalChecks
{
    internal static async Task Run(string output)
    {
        Directory.CreateDirectory(output);
        var results = new Dictionary<string, (Term Value, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        AtomicsOriginalActor? actor = null;
        try
        {
            runtime = await AtomicsHostAccess.Create();
            var image = runtime.Modules.PrepareBeam(
                AtomicsHostAccess.Resource(AtomicsOriginalNames.WorkerBeam),
                new BeamDependencySelection([AtomicsHostNames.Atomics,AtomicsHostNames.Runtime,AtomicsHostNames.Internal,
                    AtomicsHostNames.Lists,AtomicsHostNames.Maps,AtomicsHostNames.File])
            );
            AtomicsHostAccess.Require(runtime.Modules.PublishPreparedBeam([image]).Status == BeamPublicationStatus.Published);
            foreach (var export in runtime.Modules.Exports.Where(export => export.Module == AtomicsOriginalNames.Worker))
                AtomicsHostAccess.Require(ReferenceEquals(runtime.Modules.SourceOwner(export.Module, export.Function, export.Arity), image));
            actor = new AtomicsOriginalActor(runtime);
            ProcessRuntime owner = runtime;
            AtomicsOriginalActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context, AtomicsOriginalNames.Worker, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        AtomicsHostNames.Runtime,
                        AtomicsHostNames.Encode,
                        value
                    ));
                    byte[] bytes = wire.ToArray();
                    results.Add(file, (value, bytes));
                    File.WriteAllBytes(Path.Combine(output, AtomicsOriginalNames.Actual + file), bytes);
                    File.WriteAllText(
                        Path.Combine(output, AtomicsOriginalNames.Actual + file + AtomicsOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(AtomicsOriginalNames.Run, AtomicsOriginalNames.Values);
            await Capture(AtomicsOriginalNames.Stacks, AtomicsOriginalNames.StackValues);
            await Capture(AtomicsOriginalNames.ResourceStacks, AtomicsOriginalNames.ResourceValues);
        }
        catch (Exception error)
        {
            errors.Add(new { Preparation = error.ToString() });
        }
        finally
        {
            if (actor is not null) try
                {
                    await actor.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { ActorCleanup = error.ToString() });
                }
            if (runtime is not null) try
                {
                    await runtime.DisposeAsync();
                }
                catch (Exception error)
                {
                    errors.Add(new { RuntimeCleanup = error.ToString() });
                }
        }
        // No expected term enters the VM. Decode only after independent routes AND native-storage close have settled.
        var differences = new List<object>();
        var whole = new Dictionary<string, bool>();
        var raw = new Dictionary<string, bool>();
        int examined = 0, equal = 0, retainedResourceRows = 0;
        foreach (string file in new[] { AtomicsOriginalNames.Values, AtomicsOriginalNames.StackValues, AtomicsOriginalNames.ResourceValues })
        {
            byte[] bytes = AtomicsHostAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, AtomicsOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, AtomicsOriginalNames.Expected + file + AtomicsOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = results.TryGetValue(file, out var actual);
            if (file == AtomicsOriginalNames.ResourceValues)
            {
                // These full unmodified frames contain VM-local magic references. They remain independent raw evidence.
                if (present)
                {
                    Term[] profiles = IoPrintableOriginalTerms.List(actual.Value, out bool proper);
                    AtomicsHostAccess.Require(proper && profiles.Length == 5);
                    foreach (Term profile in profiles)
                    {
                        AtomicsHostAccess.Require(profile is TupleTerm { Items.Count: 3 });
                        Term[] rows = IoPrintableOriginalTerms.List(((TupleTerm)profile).Items[2], out bool properRows);
                        AtomicsHostAccess.Require(properRows && rows.Length == 9);
                        retainedResourceRows += rows.Length;
                    }
                }
                continue;
            }
            whole[file] = present && expected.Equals(actual.Value);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == AtomicsOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Value,
                    file,
                    AtomicsOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Value,
                    AtomicsOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        RuntimeAtomicsReport413? closed = runtime?.AtomicsStorage413;
        bool closedStorage = closed is { Closed: true, LiveArrays: 0, OwnedNativeBytes: 0, ActiveInvocations: 0 } && closed.Created == closed.Freed;
        File.WriteAllText(
            Path.Combine(output, AtomicsOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                ExpectedStable = AtomicsOriginalNames.StableRows,
                Examined = examined,
                Equal = equal,
                WholeStableTerms = whole,
                WholeStableRawEtf = raw,
                Errors = errors,
                Differences = differences,
                ExpectedResourceRows = AtomicsOriginalNames.ResourceRows,
                RetainedResourceRows = retainedResourceRows,
                ResourceStackCrossVmEqualityClaim = false,
                CompleteResourceRawFramesRetained = true,
                StableSourceOwnedResourceIdentityAssertionsIncluded = true,
                ClosedStorage = closedStorage,
                StorageReport = closed,
                DefaultApiOrFullContractPromotion = false
            })
        );
        AtomicsHostAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == AtomicsOriginalNames.StableRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value)
            && retainedResourceRows == AtomicsOriginalNames.ResourceRows && closedStorage);
    }
}
