using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class EtsCompressedMutationsChecks
{
    private static void ValidateOwn(Term portable, Term own, bool stacked)
    {
        using JsonDocument profile = JsonDocument.Parse(EtsCompressedMutationsAccess.Resource(EtsCompressedMutationsNames.Profile));
        string[] cases = profile.RootElement.GetProperty(EtsCompressedMutationsNames.Cases).EnumerateArray().Select(item => item.GetString()!).ToArray();
        var ownCases = profile.RootElement.GetProperty(EtsCompressedMutationsNames.OwnCases).EnumerateArray()
            .Select(item => item.GetString()!).ToHashSet(StringComparer.Ordinal);

        void Rows(Term expectedRows, Term observedRows)
        {
            Term[] main = Cons.Items(expectedRows).ToArray(), details = Cons.Items(observedRows).ToArray();
            EtsCompressedMutationsAccess.Require(main.Length == cases.Length && details.Length == cases.Length);
            for (int index = 0; index < cases.Length; index++)
            {
                var primary = (TupleTerm)main[index];
                var detail = (TupleTerm)details[index];
                bool owned = ownCases.Contains(cases[index]);
                string scope = owned ? EtsCompressedMutationsNames.OwnScope : EtsCompressedMutationsNames.PortableScope;
                EtsCompressedMutationsAccess.Require(detail.Items.Count == 3 && primary.Items[0].Equals(Term.A(cases[index]))
                    && detail.Items[0].Equals(primary.Items[0]) && detail.Items[1].Equals(Term.A(scope)));
                Term[] observations = Cons.Items(detail.Items[2]).ToArray();
                EtsCompressedMutationsAccess.Require(!owned || observations.Length != 0);
            }
        }

        if (!stacked)
        {
            Rows(portable, own);

            return;
        }
        Term[] mainProfiles = Cons.Items(portable).ToArray(), ownProfiles = Cons.Items(own).ToArray();
        EtsCompressedMutationsAccess.Require(mainProfiles.Length == 5 && ownProfiles.Length == mainProfiles.Length);
        for (int index = 0; index < mainProfiles.Length; index++)
        {
            var main = (TupleTerm)mainProfiles[index];
            var detail = (TupleTerm)ownProfiles[index];
            EtsCompressedMutationsAccess.Require(main.Items.Count == 3 && detail.Items.Count == 3
                && main.Items[0].Equals(detail.Items[0]) && main.Items[1].Equals(detail.Items[1]));
            Rows(main.Items[2], detail.Items[2]);
        }
    }

    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(EtsCompressedMutationsNames.Output,
            System.Guid.NewGuid().ToString(EtsCompressedMutationsNames.Guid)));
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
                var declared = new BeamDependencySelection([EtsCompressedMutationsNames.Ets,
                                EtsCompressedMutationsNames.Runtime, EtsCompressedMutationsNames.Subject,
                                EtsCompressedMutationsNames.Module, EtsCompressedMutationsNames.File]);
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
                    EtsCompressedMutationsAccess.Resource(EtsCompressedMutationsNames.WorkerBeam), declared));
                PreparedBeamImage observer = scope.Prepare(() => registry.PrepareBeam(
                    EtsCompressedMutationsAccess.Resource(EtsCompressedMutationsNames.ObserverBeam), declared));

                return _ =>
                {
                    EtsCompressedMutationsAccess.Require(registry.PublishPreparedBeam([facet, worker, observer]).Status == BeamPublicationStatus.Published);
                    EtsInfoOriginalPreparation.AssertPublished(registry, facet);
                    foreach (var image in new[] { worker, observer })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            EtsCompressedMutationsAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        EtsCompressedMutationsNames.Module, function));
                    var pair = (TupleTerm)value;
                    EtsCompressedMutationsAccess.Require(pair.Items.Count == 2);
                    value = pair.Items[0];
                    BitString ownWire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        EtsCompressedMutationsNames.Runtime,
                        EtsCompressedMutationsNames.Encode,
                        pair.Items[1]
                    ));
                    File.WriteAllBytes(Path.Combine(output, EtsCompressedMutationsNames.Actual + EtsCompressedMutationsNames.Own + file), ownWire.ToArray());
                    File.WriteAllText(
                        Path.Combine(
                            output,
                            EtsCompressedMutationsNames.Actual + EtsCompressedMutationsNames.Own + file + EtsCompressedMutationsNames.Json
                        ),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(pair.Items[1]))
                    );
                    File.WriteAllBytes(
                        Path.Combine(output, EtsCompressedMutationsNames.Expected + EtsCompressedMutationsNames.Own + file),
                        EtsCompressedMutationsAccess.Resource(EtsCompressedMutationsNames.Own + file)
                    );
                    ValidateOwn(value, pair.Items[1], file == EtsCompressedMutationsNames.StackValues);
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        EtsCompressedMutationsNames.Runtime,
                        EtsCompressedMutationsNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, EtsCompressedMutationsNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, EtsCompressedMutationsNames.Actual + file + EtsCompressedMutationsNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(EtsCompressedMutationsNames.Run, EtsCompressedMutationsNames.Values);
            await Capture(EtsCompressedMutationsNames.Stacks, EtsCompressedMutationsNames.StackValues);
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
        foreach (string file in new[] { EtsCompressedMutationsNames.Values, EtsCompressedMutationsNames.StackValues })
        {
            byte[] bytes = EtsCompressedMutationsAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, EtsCompressedMutationsNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, EtsCompressedMutationsNames.Expected + file + EtsCompressedMutationsNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == EtsCompressedMutationsNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    EtsCompressedMutationsNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    EtsCompressedMutationsNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, EtsCompressedMutationsNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = EtsCompressedMutationsNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedFiftyOneNativeFacet = true,
                WholeOriginalEts51Claim = false,
                OwnPidArgumentSourcePredicate = false,
                PriorNativePidRawDifferencesRetained = false,
                MatchedWorkerArity = 2,
                PortableFullTermRows = EtsCompressedMutationsNames.FullTermRows,
                SourceOwnedCursorProtocolRows = EtsCompressedMutationsNames.OwnProtocolRows,
                OpaqueCursorRepresentationEquality = false,
                OwnInputsAndOutcomesRetainedWithoutNormalization = true,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        EtsCompressedMutationsAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == EtsCompressedMutationsNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
