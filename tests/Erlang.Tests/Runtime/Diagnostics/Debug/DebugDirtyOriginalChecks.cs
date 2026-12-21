using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DebugDirtyOriginalChecks
{
    internal static async Task Run()
    {
        var corpusClock539 = System.Diagnostics.Stopwatch.StartNew();
        string output = Path.GetFullPath(Path.Combine(DebugDirtyOriginalNames.Output,
            System.Guid.NewGuid().ToString(DebugDirtyOriginalNames.Guid)));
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
                        RuntimeBootstrapDebugDirty424.Register(owner, registry);
                    }
                    {
                        RuntimeBootstrapAtomics.Register(owner, registry);
                    }
                });
                var declared = new BeamDependencySelection(["erlang", "prim_file", "erts_internal", "erts_debug", "atomics", "lists", "maps", "binary"]);
                var helpers = new[] { "atomics", "lists", "maps" }.Select(module => scope.Prepare(() => registry.PrepareBeam(AtomicsHostAccess.Resource(module + ".beam"), declared))).ToArray();
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(DebugDirtyOriginalAccess.Resource(DebugDirtyOriginalNames.FacetBeam), declared));
                DebugDirtyOriginalAccess.Require(facet.Name == "erts_debug" && facet.NativePrimitiveExports.Count == 4);
                foreach (var signature in new[] { new BeamFunctionSignature("dirty_cpu", 2), new BeamFunctionSignature("dirty_io", 2), new BeamFunctionSignature("dirty", 3), new BeamFunctionSignature("same", 2) })
                    DebugDirtyOriginalAccess.Require(facet.NativePrimitiveExports.Contains(signature));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(DebugDirtyOriginalAccess.Resource(DebugDirtyOriginalNames.WorkerBeam), declared));
                _ = DebugDirtyGuestCaptureAccess.Resource(DebugDirtyOriginalNames.AdapterSource565);
                PreparedBeamImage adapter = scope.Prepare(() => registry.PrepareBeam(
                    DebugDirtyGuestCaptureAccess.Resource(DebugDirtyOriginalNames.AdapterBeam565),
                    new BeamDependencySelection([DebugDirtyOriginalNames.Runtime, DebugDirtyOriginalNames.Module])
                ));
                DebugDirtyOriginalAccess.Require(adapter.Name == DebugDirtyOriginalNames.AdapterModule565
                    && adapter.NativePrimitiveExports.Count == 0);

                return _ =>
                {
                    DebugDirtyOriginalAccess.Require(registry.PublishPreparedBeam(helpers.Concat(new[] { facet, worker, adapter }).ToArray()).Status == BeamPublicationStatus.Published);
                    DebugDirtyOriginalAccess.Require(registry.Exports.Count(export => export.Module == DebugDirtyOriginalNames.Internal) == 6);
                    foreach (var image in new[] { facet, worker, adapter })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            DebugDirtyOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                };
            }
            );
            actor = new RuntimeNodeFoundationHostActor(owner);
            RuntimeNodeFoundationHostActor caller = actor;

            async Task Capture(string function, string file)
            {
                try
                {
                    // Each aggregate capture consumes only the remainder of
                    // the EXISTING absolute whole-corpus budget. The harness
                    // still enforces those same 120 seconds over the entire test.
                    TimeSpan remaining539 = TimeSpan.FromSeconds(DebugDirtyOriginalNames.OuterBudgetSeconds)
                        - corpusClock539.Elapsed;
                    if (remaining539 <= TimeSpan.Zero) throw new TimeoutException();
                    // Only the already encoded binary crosses this public HOST
                    // boundary; guest evaluation and encoding share one call.
                    BitString wire = (BitString)await caller.InvokeWithDeadline500Async(async context => await owner.Modules.Call(context,
                        DebugDirtyOriginalNames.AdapterModule565, function), remaining539);
                    Term value = OwnedFunctionOriginalTerms.Decode(wire.ToArray());
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DebugDirtyOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DebugDirtyOriginalNames.Actual + file + DebugDirtyOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DebugDirtyOriginalNames.AdapterValues565, DebugDirtyOriginalNames.Values);
            await Capture(DebugDirtyOriginalNames.AdapterStacks565, DebugDirtyOriginalNames.StackValues);
            await Capture(DebugDirtyOriginalNames.AdapterOwn565, DebugDirtyOriginalNames.OwnValues565);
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
        try
        {
            DebugDirtyOriginalProvenance.Check();
        }
        catch (Exception error)
        {
            errors.Add(new { OriginalProvenance = error.ToString() });
        }
        // Decode expectations only after both independent routes and real owner cleanup.
        var differences = new List<object>();
        int examined = 0, equal = 0;
        var whole = new Dictionary<string, bool>();
        var raw = new Dictionary<string, bool>();
        foreach (string file in new[] { DebugDirtyOriginalNames.Values, DebugDirtyOriginalNames.StackValues })
        {
            byte[] bytes = DebugDirtyOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DebugDirtyOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DebugDirtyOriginalNames.Expected + file + DebugDirtyOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DebugDirtyOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DebugDirtyOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DebugDirtyOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        bool ownState = false;
        try
        {
            byte[] expectedOwn = DebugDirtyOriginalAccess.Resource("own-state.etf");
            File.WriteAllBytes(Path.Combine(output, "expected-own-state.etf"), expectedOwn);
            Term source = OwnedFunctionOriginalTerms.Decode(expectedOwn);
            File.WriteAllText(
                Path.Combine(output, "expected-own-state.etf.json"),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(source))
            );
            DebugDirtyOriginalOwnState.Check(source);
            DebugDirtyOriginalOwnState.Check(captured["own-state.etf"].Term);
            ownState = true;
        }
        catch (Exception error)
        {
            errors.Add(new { OwnStateProtocol = error.ToString() });
        }
        File.WriteAllText(
            Path.Combine(output, DebugDirtyOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DebugDirtyOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OwnStateProtocol = ownState,
                OwnStateRows = 12,
                RawOwnStateRetained = true,
                OwnStateRawCrossVmEquality = false,
                SourceDerivedPartialDebug = true,
                WholeOriginalDebugClaim = false,
                PhysicalNumericEqualityClaim = false,
                OriginalFailedReceiptPreserved = true,
                AcceptedPassiveGateSuccessor = true,
                ActualRunningStateComparedBySeparateHostControls = true,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DebugDirtyOriginalAccess.Require(ownState && errors.Count == 0 && differences.Count == 0
            && examined == DebugDirtyOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value));
    }
}
