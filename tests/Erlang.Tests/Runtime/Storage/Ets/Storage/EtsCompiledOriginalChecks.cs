using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class EtsCompiledOriginalChecks
{
    internal static Task Strict() => Run(false);

    internal static Task Own() => Run(true);

    private static async Task Run(bool own)
    {
        string output = Path.GetFullPath(Path.Combine(EtsCompiledOriginalNames.Output,
            System.Guid.NewGuid().ToString(EtsCompiledOriginalNames.Guid)));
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
                var declared = new BeamDependencySelection([EtsCompiledOriginalNames.Ets,
                                EtsCompiledOriginalNames.Runtime, EtsCompiledOriginalNames.Subject, EtsCompiledOriginalNames.Module]);
                await owner.InitializeModulesAsync(_ => EtsCompiledOriginalPreparation.Register171(owner, registry, declared));
                PreparedBeamImage facet = EtsCompiledOriginalPreparation.Prepare171(
                    owner,
                    registry,
                    declared,
                    scope
                );
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(
                    EtsCompiledOriginalAccess.Resource(EtsCompiledOriginalNames.WorkerBeam), declared));
                PreparedBeamImage observer = scope.Prepare(() => registry.PrepareBeam(
                    EtsCompiledOriginalAccess.Resource(EtsCompiledOriginalNames.ObserverBeam), declared));

                return _ =>
                {
                    EtsCompiledOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker, observer]).Status == BeamPublicationStatus.Published);
                    EtsCompiledOriginalPreparation.AssertPublished(registry, facet);
                    foreach (var image in new[] { worker, observer })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            EtsCompiledOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        EtsCompiledOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        EtsCompiledOriginalNames.Runtime,
                        EtsCompiledOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, EtsCompiledOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, EtsCompiledOriginalNames.Actual + file + EtsCompiledOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                    if (own)
                    {
                        var rows = file == EtsCompiledOriginalNames.OwnValues ? new[] { value }
                            : Cons.Items(value).Select(profile => ((TupleTerm)profile).Items[2]).ToArray();
                        foreach (Term rowsTerm in rows)
                            _ = await caller.InvokeAsync(async context => await owner.Modules.Call(
                                context,
                                EtsCompiledOriginalNames.Module,
                                EtsCompiledOriginalNames.Verify,
                                rowsTerm
                            ));
                    }

                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(
                own ? EtsCompiledOriginalNames.OwnRun : EtsCompiledOriginalNames.Run,
                own ? EtsCompiledOriginalNames.OwnValues : EtsCompiledOriginalNames.Values
            );
            await Capture(
                own ? EtsCompiledOriginalNames.OwnStacks : EtsCompiledOriginalNames.Stacks,
                own ? EtsCompiledOriginalNames.OwnStackValues : EtsCompiledOriginalNames.StackValues
            );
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
        foreach (string file in own ? new[] { EtsCompiledOriginalNames.OwnValues, EtsCompiledOriginalNames.OwnStackValues } : new[] { EtsCompiledOriginalNames.Values, EtsCompiledOriginalNames.StackValues })
        {
            byte[] bytes = EtsCompiledOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, EtsCompiledOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, EtsCompiledOriginalNames.Expected + file + EtsCompiledOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            if (own)
                equal += EtsCompiledOriginalProtocol.Compare(
                    expected,
                    actual.Term,
                    file == EtsCompiledOriginalNames.OwnStackValues,
                    differences,
                    ref examined
                );
            else equal += file == EtsCompiledOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    EtsCompiledOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    EtsCompiledOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, EtsCompiledOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = own ? EtsCompiledOriginalNames.OwnWholeRows : EtsCompiledOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                SourceDerivedThreeNativeFacet = true,
                OwnStateProtocol = own,
                RawCrossVmEqualityRequired = !own,
                WholeOriginalEts51Claim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        EtsCompiledOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == (own ? EtsCompiledOriginalNames.OwnWholeRows : EtsCompiledOriginalNames.WholeRows) && equal == examined
            && (own || whole.Values.All(value => value) && raw.Values.All(value => value)));
    }
}
