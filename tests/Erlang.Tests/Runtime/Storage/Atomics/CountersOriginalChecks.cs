using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class CountersOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(CountersOriginalNames.Output,
            System.Guid.NewGuid().ToString(CountersOriginalNames.Guid)));
        Directory.CreateDirectory(output);
        var captured = new Dictionary<string, (Term Term, byte[] Bytes)>();
        var errors = new List<object>();
        ProcessRuntime? runtime = null;
        RuntimeNodeFoundationHostActor? actor = null;
        string? expectedPrefix = null;
        object? actualProfile = null;
        try
        {
            runtime = new ProcessRuntime(1);
            ProcessRuntime owner = runtime;
            using PreparedBeamImage facet = CountersOriginalPreparation.Prepare(owner, owner.Modules);
            var declared = new BeamDependencySelection([CountersOriginalNames.Internal,
                CountersOriginalNames.Runtime, CountersOriginalNames.File, CountersOriginalNames.Module]);
            using PreparedBeamImage worker = owner.Modules.PrepareBeam(
                CountersOriginalAccess.Resource(CountersOriginalNames.WorkerBeam), declared);
            await owner.InitializeModulesAsync(registry =>
            {
                CountersOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                CountersOriginalPreparation.AssertPublished(registry, facet);
                foreach (var image in new[] { worker })
                    foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                        CountersOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
            });
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;
            _ = await caller.InvokeAsync(async context =>
            {
                var profile = await CountersOriginalProfile.Select(context);
                expectedPrefix = profile.Prefix;
                actualProfile = new
                {
                    profile.DebugCompiled,
                    profile.WordSize,
                    profile.Schedulers,
                    profile.Online,
                    profile.DebugHeader,
                    ExpectedResourcePrefix = profile.Prefix
                };

                return Nil.Value;
            });

            async Task Capture(string function, string file)
            {
                try
                {
                    Term value = await caller.InvokeAsync(async context => await owner.Modules.Call(context,
                        CountersOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        CountersOriginalNames.Runtime,
                        CountersOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, CountersOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, CountersOriginalNames.Actual + file + CountersOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(CountersOriginalNames.Run, CountersOriginalNames.Values);
            await Capture(CountersOriginalNames.Stacks, CountersOriginalNames.StackValues);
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
        foreach (string file in new[] { CountersOriginalNames.Values, CountersOriginalNames.StackValues })
        {
            if (expectedPrefix is null) continue;
            byte[] bytes = CountersOriginalAccess.ProfileResource616(file, expectedPrefix);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, CountersOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, CountersOriginalNames.Expected + file + CountersOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == CountersOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    CountersOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    CountersOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, CountersOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                ActualRuntimeProfile = actualProfile,
                Expected = CountersOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedPartialInternal = true,
                WholeOriginalInternal71Claim = false,
                ProfileArity = 5,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        CountersOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == CountersOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
