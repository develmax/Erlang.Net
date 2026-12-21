using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class BootstrapSchedulerOriginalChecks
{
    internal static async Task Run()
    {
        byte[] image = BootstrapSchedulerOriginalAccess.Resource(BootstrapSchedulerOriginalNames.Beam);
        // Explicit opt-in native setter, followed by the actual ordinary source loader.
        // No default-provider or whole erts_internal source-image claim.
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(BootstrapSchedulerOriginalNames.Runtime)
        ]);
        await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(selection, CancellationToken.None);
        BootstrapSchedulerOriginalAccess.Require(!runtime.Modules.HasExport(
            BootstrapSchedulerOriginalNames.NativeModule, BootstrapSchedulerOriginalNames.NativeFunction, 1));
        RuntimeBootstrapScheduler.Register(runtime, runtime.Modules);
        bool nativeQualified = (bool)BeamBinaryHostAccess.Call(
            runtime.Modules,
            BootstrapSchedulerOriginalNames.NativeEntryMethod,
            BootstrapSchedulerOriginalNames.NativeModule,
            BootstrapSchedulerOriginalNames.NativeFunction,
            1
        );
        BootstrapSchedulerOriginalAccess.Require(nativeQualified
            && runtime.Modules.SourceOwner(BootstrapSchedulerOriginalNames.NativeModule,
                BootstrapSchedulerOriginalNames.NativeFunction, 1) is null);
        var dependencies = new BeamDependencySelection([
            BootstrapSchedulerOriginalNames.Runtime, BootstrapSchedulerOriginalNames.NativeModule
        ]);
        PreparedBeamImage prepared = runtime.Modules.PrepareBeam(image, dependencies);
        BootstrapSchedulerOriginalAccess.Require(prepared.Name == BootstrapSchedulerOriginalNames.Module
            && prepared.NativePrimitiveExports.Count == 0
            && prepared.RegistryModuleDependencies.SetEquals([
                BootstrapSchedulerOriginalNames.Runtime, BootstrapSchedulerOriginalNames.NativeModule])
            && !runtime.Modules.IsModuleLoaded(prepared.Name));
        BootstrapSchedulerOriginalAccess.Require(runtime.Modules.PublishPreparedBeam(prepared).Status == BeamPublicationStatus.Published);
        BootstrapSchedulerOriginalAccess.Require(runtime.NativePrimitives.Selection == RuntimeNativePrimitives.None
            && runtime.NativePrimitives.Bindings.Count == 0
            && runtime.LibrarySelection.Modules.Count == 1
            && runtime.LibrarySelection.Modules.All(module => module.Module == BootstrapSchedulerOriginalNames.Runtime
                && module.Backend == RuntimeModuleBackend.Managed)
            && ReferenceEquals(runtime.Modules.SourceOwner(prepared.Name, BootstrapSchedulerOriginalNames.Run, 0), prepared)
            && runtime.Modules.Exports.Where(value => value.Module == prepared.Name)
                .All(value => ReferenceEquals(runtime.Modules.SourceOwner(value.Module, value.Function, value.Arity), prepared)));
        string output = Path.Combine(BootstrapSchedulerOriginalNames.ArtifactRoot,
            Guid.NewGuid().ToString(BootstrapSchedulerOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var errors = new List<object>();
        var baselineProcesses = runtime.ProcessSnapshot().ToHashSet();

        async Task<(Term? Value, byte[]? Bytes)> Capture(string function, string raw, string typed)
        {
            try
            {
                Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context, BootstrapSchedulerOriginalNames.Module, function
                ));
                BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    BootstrapSchedulerOriginalNames.Runtime,
                    BootstrapSchedulerOriginalNames.Encode,
                    value
                ));
                File.WriteAllBytes(Path.Combine(output, raw), bytes.ToArray());
                File.WriteAllText(Path.Combine(output, typed), JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(value)));

                return (value, bytes.ToArray());
            }
            catch (Exception error)
            {
                errors.Add(new { Function = function, Failure = error.ToString() });

                return (null, null);
            }
        }
        var actualValues = await Capture(
            BootstrapSchedulerOriginalNames.Run,
            BootstrapSchedulerOriginalNames.ActualValues,
            BootstrapSchedulerOriginalNames.TypedActualValues
        );
        var actualStacks = await Capture(
            BootstrapSchedulerOriginalNames.Stacks,
            BootstrapSchedulerOriginalNames.ActualStacks,
            BootstrapSchedulerOriginalNames.TypedActualStacks
        );
        bool setterStateRestored = !runtime.CaptureManagedSchedulerWallTime().Enabled;
        var nativeSnapshot = runtime.NativePrimitives;
        var selectedImages = runtime.LibrarySelection.Modules.Select(module => new { module.Module, module.Backend, module.InputSha256 }).ToArray();
        bool noGuestChildrenRemain = baselineProcesses.SetEquals(runtime.ProcessSnapshot());
        bool actorMailboxEmpty = (await actor.Ready).Mailbox.Count == 0;
        try
        {
            await actor.DisposeAsync();
        }
        catch (Exception error)
        {
            errors.Add(new { ActorCleanup = error.ToString() });
        }
        try
        {
            await runtime.DisposeAsync();
        }
        catch (Exception error)
        {
            errors.Add(new { RuntimeCleanup = error.ToString() });
        }
        // Both actual routes and explicit cleanup settle before pure expectation decode.
        byte[] originalValues = BootstrapSchedulerOriginalAccess.Resource(BootstrapSchedulerOriginalNames.ValuesFile);
        byte[] originalStacks = BootstrapSchedulerOriginalAccess.Resource(BootstrapSchedulerOriginalNames.StacksFile);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(originalValues);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(originalStacks);
        File.WriteAllBytes(Path.Combine(output, BootstrapSchedulerOriginalNames.ExpectedValues), originalValues);
        File.WriteAllBytes(Path.Combine(output, BootstrapSchedulerOriginalNames.ExpectedStacks), originalStacks);
        File.WriteAllText(
            Path.Combine(output, BootstrapSchedulerOriginalNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, BootstrapSchedulerOriginalNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0, equal = 0;
        if (actualValues.Value is not null)
            equal += IoPrintableOriginalComparison.Rows(
                expectedValues,
                actualValues.Value,
                BootstrapSchedulerOriginalNames.Run,
                BootstrapSchedulerOriginalNames.Rows,
                differences,
                ref examined
            );
        if (actualStacks.Value is not null)
            equal += Profiles(
                expectedStacks,
                actualStacks.Value,
                differences,
                ref examined
            );
        bool wholeValues = expectedValues.Equals(actualValues.Value);
        bool wholeStacks = expectedStacks.Equals(actualStacks.Value);
        bool rawValues = actualValues.Bytes is not null && originalValues.AsSpan().SequenceEqual(actualValues.Bytes);
        bool rawStacks = actualStacks.Bytes is not null && originalStacks.AsSpan().SequenceEqual(actualStacks.Bytes);
        File.WriteAllText(
            Path.Combine(output, BootstrapSchedulerOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = BootstrapSchedulerOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeValuesEqual = wholeValues,
                WholeStacksEqual = wholeStacks,
                WholeRawValuesEqual = rawValues,
                WholeRawStacksEqual = rawStacks,
                NativeProviders = nativeSnapshot,
                OptionalNativeSetterQualified = nativeQualified,
                SetterStateRestored = setterStateRestored,
                DefaultCoreRegistrationChanged = false,
                ExplicitSourceWorker = true,
                SourceImageSha256 = Convert.ToHexString(SHA256.HashData(image)),
                SourceImages = selectedImages,
                Errors = errors,
                NoGuestChildrenRemain = noGuestChildrenRemain,
                ActorMailboxEmpty = actorMailboxEmpty,
                Differences = differences,
                FrameProjection = false,
                ProfileArity = 2,
                ProfileEnvelopeRewritten = false,
                PhysicalSchedulerCounterEqualityClaim = false,
                CompatibilityPromotion = false
            })
        );
        BootstrapSchedulerOriginalAccess.Require(setterStateRestored && noGuestChildrenRemain && actorMailboxEmpty
            && errors.Count == 0 && differences.Count == 0
            && examined == BootstrapSchedulerOriginalNames.WholeRows && equal == examined
            && wholeValues && wholeStacks && rawValues && rawStacks);
    }

    private static int Profiles(
        Term expected,
        Term actual,
        List<object> differences,
        ref int examined
    )
    {
        Term[] left = IoPrintableOriginalTerms.List(expected, out bool originalProper);
        Term[] right = IoPrintableOriginalTerms.List(actual, out bool actualProper);
        if (!originalProper || !actualProper || left.Length != BootstrapSchedulerOriginalNames.ProfileCount
            || right.Length != BootstrapSchedulerOriginalNames.ProfileCount)
            differences.Add(new
            {
                OriginalProper = originalProper,
                ActualProper = actualProper,
                OriginalProfiles = left.Length,
                ActualProfiles = right.Length
            });
        int equal = 0;
        for (int index = 0; index < Math.Max(left.Length, right.Length); index++)
        {
            Term? original = index < left.Length ? left[index] : null;
            Term? observed = index < right.Length ? right[index] : null;
            if (original is not TupleTerm { Items.Count: 2 } first || observed is not TupleTerm { Items.Count: 2 } second)
            {
                differences.Add(new
                {
                    Profile = index,
                    InvalidShape = true,
                    Original = original is null ? null : OwnedFunctionOriginalTerms.Typed(original),
                    Actual = observed is null ? null : OwnedFunctionOriginalTerms.Typed(observed)
                });
                continue;
            }
            if (!first.Items[0].Equals(second.Items[0]))
                differences.Add(new
                {
                    Profile = index,
                    HeaderEqual = false,
                    Original = OwnedFunctionOriginalTerms.Typed(first),
                    Actual = OwnedFunctionOriginalTerms.Typed(second)
                });
            equal += IoPrintableOriginalComparison.Rows(
                first.Items[1],
                second.Items[1],
                index,
                BootstrapSchedulerOriginalNames.Rows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
