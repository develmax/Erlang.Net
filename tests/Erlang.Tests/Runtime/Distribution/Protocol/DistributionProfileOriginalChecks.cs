using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class DistributionProfileOriginalChecks
{
    internal static async Task Run()
    {
        string output = Path.GetFullPath(Path.Combine(DistributionProfileOriginalNames.Output,
            System.Guid.NewGuid().ToString(DistributionProfileOriginalNames.Guid)));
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
                    RuntimeBootstrapDistributionProfile429.Register(owner, registry);
                });
                var declared = new BeamDependencySelection([DistributionProfileOriginalNames.Runtime, DistributionProfileOriginalNames.File, DistributionProfileOriginalNames.Internal]);
                PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(DistributionProfileOriginalAccess.Resource(DistributionProfileOriginalNames.FacetBeam), declared));
                DistributionProfileOriginalAccess.Require(facet.Name == DistributionProfileOriginalNames.Internal
                    && facet.NativePrimitiveExports.Count == DistributionProfileOriginalNames.NativeCount
                    && DistributionProfileOriginalNames.NativeSignatures.All(signature => facet.NativePrimitiveExports.Contains(signature)));
                PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(DistributionProfileOriginalAccess.Resource(DistributionProfileOriginalNames.WorkerBeam), declared));

                return _ =>
                {
                    DistributionProfileOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                    foreach (var image in new[] { facet, worker })
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            DistributionProfileOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                    DistributionProfileOriginalAccess.Require(registry.Exports.Count(export => export.Module == facet.Name) == DistributionProfileOriginalNames.FacetExports);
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
                        DistributionProfileOriginalNames.Module, function));
                    BitString wire = (BitString)await caller.InvokeAsync(async context => await owner.Modules.Call(
                        context,
                        DistributionProfileOriginalNames.Runtime,
                        DistributionProfileOriginalNames.Encode,
                        value
                    ));
                    captured.Add(file, (value, wire.ToArray()));
                    File.WriteAllBytes(Path.Combine(output, DistributionProfileOriginalNames.Actual + file), wire.ToArray());
                    File.WriteAllText(
                        Path.Combine(output, DistributionProfileOriginalNames.Actual + file + DistributionProfileOriginalNames.Json),
                        JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value))
                    );
                }
                catch (Exception error)
                {
                    errors.Add(new { Route = file, Failure = error.ToString() });
                }
            }
            await Capture(DistributionProfileOriginalNames.Run, DistributionProfileOriginalNames.Values);
            await Capture(DistributionProfileOriginalNames.Stacks, DistributionProfileOriginalNames.StackValues);
            await Capture(DistributionProfileOriginalNames.ProfileFunction, DistributionProfileOriginalNames.ProfileRecord);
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
        foreach (string file in new[] { DistributionProfileOriginalNames.Values, DistributionProfileOriginalNames.StackValues })
        {
            byte[] bytes = DistributionProfileOriginalAccess.Resource(file);
            Term expected = OwnedFunctionOriginalTerms.Decode(bytes);
            File.WriteAllBytes(Path.Combine(output, DistributionProfileOriginalNames.Expected + file), bytes);
            File.WriteAllText(
                Path.Combine(output, DistributionProfileOriginalNames.Expected + file + DistributionProfileOriginalNames.Json),
                JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expected))
            );
            bool present = captured.TryGetValue(file, out var actual);
            whole[file] = present && expected.Equals(actual.Term);
            raw[file] = present && bytes.AsSpan().SequenceEqual(actual.Bytes);
            if (!present) continue;
            equal += file == DistributionProfileOriginalNames.Values
                ? IoPrintableOriginalComparison.Rows(
                    expected,
                    actual.Term,
                    file,
                    DistributionProfileOriginalNames.Rows,
                    differences,
                    ref examined
                )
                : IoPrintableOriginalComparison.Profiles(
                    expected,
                    actual.Term,
                    DistributionProfileOriginalNames.Rows,
                    differences,
                    ref examined
                );
        }
        byte[] nativeProfile = DistributionProfileOriginalAccess.Resource(DistributionProfileOriginalNames.ProfileRecord);
        Term nativeRecord = OwnedFunctionOriginalTerms.Decode(nativeProfile);
        File.WriteAllBytes(
            Path.Combine(output, DistributionProfileOriginalNames.Expected + DistributionProfileOriginalNames.ProfileRecord),
            nativeProfile
        );
        File.WriteAllText(
            Path.Combine(
                output,
                DistributionProfileOriginalNames.Expected + DistributionProfileOriginalNames.ProfileRecord + DistributionProfileOriginalNames.Json
            ),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(nativeRecord))
        );
        bool ownRecordValid = captured.TryGetValue(DistributionProfileOriginalNames.ProfileRecord, out var ownRecord)
            && ownRecord.Term is TupleTerm { Items.Count: 6 } record
            && record.Items[0].Equals(Term.A(DistributionProfileOriginalNames.Record))
            && record.Items.Skip(1).All(value => value is Integer integer && integer.Value >= 0 && integer.Value <= ulong.MaxValue);
        File.WriteAllText(
            Path.Combine(output, DistributionProfileOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = DistributionProfileOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeTerms = whole,
                WholeRawEtf = raw,
                Errors = errors,
                Differences = differences,
                OriginalCompiledWorkerUnchanged = true,
                SourceDerivedOneStubFacet = true,
                ExactOtpCapabilityBitmapEqualityClaim = false,
                ActualSourceOwnershipChecked = true,
                ActualOwnCapabilityProfile = true,
                WholeOriginalInternalImageClaim = false,
                OwnProfileRecordSchemaValid = ownRecordValid,
                NativeAndOwnProfileRecordsRetainedSeparately = true,
                ProfileRecordRawEqualityClaim = false,
                PhysicalNumericEqualityClaim = false,
                ProfileArity = 3,
                Projection = false,
                ApiOrFullContractPromotion = false
            })
        );
        DistributionProfileOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == DistributionProfileOriginalNames.WholeRows && equal == examined
            && whole.Values.All(value => value) && raw.Values.All(value => value) && ownRecordValid);
    }
}
