using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DebugCodeOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DebugCodeOriginalNames.Output,
            System.Guid.NewGuid().ToString(DebugCodeOriginalNames.Guid)));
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
                    RuntimeBootstrapDebugCode427.Register(owner, registry);
                });
                var declared = new BeamDependencySelection([DebugCodeOriginalNames.Runtime, DebugCodeOriginalNames.File, DebugCodeOriginalNames.Internal]);
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(DebugCodeOriginalAccess.Resource(DebugCodeOriginalNames.FacetBeam), declared));
                DebugCodeOriginalAccess.Require(facet.Name == DebugCodeOriginalNames.Internal && facet.NativePrimitiveExports.Count == 2
                    && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature("disassemble", 1)) && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature("interpreter_size", 0)));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(DebugCodeOriginalAccess.Resource(DebugCodeOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    DebugCodeOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    DebugCodeOriginalAccess.Require(registry.Exports.Count(export => export.Module == DebugCodeOriginalNames.Internal) == 4);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            DebugCodeOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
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
                        DebugCodeOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DebugCodeOriginalNames.Runtime,
                        DebugCodeOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DebugCodeOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DebugCodeOriginalNames.Actual + file + DebugCodeOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            Term witness = await caller.InvokeAsync(async context => await owner.Modules.Call(context, DebugCodeOriginalNames.Module, "witness"));
            DebugCodeOriginalAccess.Require(witness.Equals(Term.Tuple(Term.A("managed_execution_witness"), Term.I(13))));
            await Capture(DebugCodeOriginalNames.Run, DebugCodeOriginalNames.Values);
            await Capture(DebugCodeOriginalNames.Stacks, DebugCodeOriginalNames.StackValues);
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
        bool originalJit = false;
        try
        {
            using JsonDocument receipt = JsonDocument.Parse(DebugCodeOriginalAccess.Resource("original-completion.json"));
            JsonElement proof = receipt.RootElement;
            originalJit = proof.GetProperty("Passed").GetBoolean() && proof.GetProperty("OriginalJitProfilePassed").GetBoolean()
                && proof.GetProperty("WholeRows").GetInt32() == 126 && !proof.GetProperty("ExpectedRewritten").GetBoolean();
            Term profile = OwnedFunctionOriginalTerms.Decode(DebugCodeOriginalAccess.Resource("profile.etf"));
            originalJit &= profile is TupleTerm { Items.Count: 3 } p && p.Items[0].Equals(Term.A("jit"));
            File.WriteAllText(
                Path.Combine(output, "original-profile.etf.json"),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(profile))
            );
        }
        catch (Exception error)
        {
            errors.Add(new { OriginalBackendProfile = error.ToString() });
        }
        // Decode expectations only after both independent routes and real owner cleanup.
        var differences = new List<object>();
        int examined = 0, equal = 0;
        var whole = new Dictionary<string, bool>();
        var raw = new Dictionary<string, bool>();
        foreach (string file in new[] { DebugCodeOriginalNames.Values, DebugCodeOriginalNames.StackValues })
        {
            byte[] bytes = DebugCodeOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DebugCodeOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DebugCodeOriginalNames.Expected + file + DebugCodeOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DebugCodeOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DebugCodeOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DebugCodeOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        File.WriteAllText(
            Path.Combine(output, DebugCodeOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DebugCodeOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                ActualOriginalJitProfile = originalJit,
                ActualManagedWitnessExecuted = true,
                SourceDerivedPartialDebug = true,
                WholeOriginalDebugClaim = false,
                PhysicalNumericEqualityClaim = false,
                OriginalCompilerVmRerunFromConsumer = false,
                ActualBackendOwnerComparedBySeparateHostControls = true,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DebugCodeOriginalAccess.Require(originalJit && errors.Count == 0 && differences.Count == 0
            && examined == DebugCodeOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
