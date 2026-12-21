using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class NativeProviderMetadataOriginalChecks
{
    internal static async Task Run()
    {
        byte[] image = NativeProviderMetadataOriginalAccess.Resource(NativeProviderMetadataOriginalNames.Beam);
        // Ordinary explicit source loader. Metadata helpers are non-native;
        // strict factory static-import validation is intentionally unchanged.
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(NativeProviderMetadataOriginalNames.Runtime)
        ]);
        await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(
            selection, NativeProviderNames.Providers, CancellationToken.None);
        var dependencies = new BeamDependencySelection([
            NativeProviderMetadataOriginalNames.Runtime,
            NativeProviderNames.Ets, NativeProviderNames.Module
        ]);
        PreparedBeamImage prepared = runtime.Modules.PrepareBeam(image, dependencies);
        NativeProviderMetadataOriginalAccess.Require(prepared.Name == NativeProviderMetadataOriginalNames.Module
            && prepared.NativePrimitiveExports.Count == 0 && !runtime.Modules.IsModuleLoaded(prepared.Name));
        NativeProviderMetadataOriginalAccess.Require(runtime.Modules.PublishPreparedBeam(prepared).Status == BeamPublicationStatus.Published);
        NativeProviderAccess.Both(runtime);
        NativeProviderMetadataOriginalAccess.Require(runtime.NativePrimitives.Bindings.Count == NativeProviderMetadataNames.NativeCount
            && runtime.LibrarySelection.Modules.Count == 1
            && runtime.LibrarySelection.Modules.All(module => module.Module == NativeProviderMetadataOriginalNames.Runtime
                && module.Backend == RuntimeModuleBackend.Managed)
            && runtime.Modules.Exports.Where(value => value.Module == prepared.Name)
                .All(value => ReferenceEquals(runtime.Modules.SourceOwner(value.Module, value.Function, value.Arity), prepared)));
        string output = Path.Combine(
            NativeProviderMetadataOriginalNames.ArtifactRoot,
            Guid.NewGuid().ToString(NativeProviderMetadataOriginalNames.GuidFormat)
        );
        Directory.CreateDirectory(output);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var errors = new List<object>();

        async Task<(Term? Value, byte[]? Bytes)> Capture(string function, string raw, string typed)
        {
            try
            {
                Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context, NativeProviderMetadataOriginalNames.Module, function
                ));
                BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    NativeProviderMetadataOriginalNames.Runtime,
                    NativeProviderMetadataOriginalNames.Encode,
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
            NativeProviderMetadataOriginalNames.Run,
            NativeProviderMetadataOriginalNames.ActualValues,
            NativeProviderMetadataOriginalNames.TypedActualValues
        );
        var actualStacks = await Capture(
            NativeProviderMetadataOriginalNames.Stacks,
            NativeProviderMetadataOriginalNames.ActualStacks,
            NativeProviderMetadataOriginalNames.TypedActualStacks
        );
        // Both actual guest routes settle before any passive expectation decode.
        byte[] originalValues = NativeProviderMetadataOriginalAccess.Resource(NativeProviderMetadataOriginalNames.ValuesFile);
        byte[] originalStacks = NativeProviderMetadataOriginalAccess.Resource(NativeProviderMetadataOriginalNames.StacksFile);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(originalValues);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(originalStacks);
        File.WriteAllBytes(Path.Combine(output, NativeProviderMetadataOriginalNames.ExpectedValues), originalValues);
        File.WriteAllBytes(Path.Combine(output, NativeProviderMetadataOriginalNames.ExpectedStacks), originalStacks);
        File.WriteAllText(
            Path.Combine(output, NativeProviderMetadataOriginalNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, NativeProviderMetadataOriginalNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0, equal = 0;
        if (actualValues.Value is not null)
            equal += IoPrintableOriginalComparison.Rows(
                expectedValues,
                actualValues.Value,
                NativeProviderMetadataOriginalNames.Run,
                NativeProviderMetadataOriginalNames.Rows,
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
            Path.Combine(output, NativeProviderMetadataOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = NativeProviderMetadataOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeValuesEqual = wholeValues,
                WholeStacksEqual = wholeStacks,
                WholeRawValuesEqual = rawValues,
                WholeRawStacksEqual = rawStacks,
                NativeProviders = runtime.NativePrimitives,
                SourceImageSha256 = Convert.ToHexString(SHA256.HashData(image)),
                SourceImages = runtime.LibrarySelection.Modules.Select(module => new { module.Module, module.Backend, module.InputSha256 }),
                Errors = errors,
                Differences = differences,
                FrameProjection = false,
                ProfileArity = 2,
                ProfileEnvelopeRewritten = false,
                OrdinaryExplicitSourcePublication = true,
                StrictFactoryStaticImportWaiver = false,
                HelpersNativeRelabelled = false,
                ActualNativeBindings = runtime.NativePrimitives.Bindings.Count,
                NativeHelperExports = NativeProviderMetadataNames.MetadataCount,
                WholeEtsOrPersistentModuleExecutionClaim = false,
                CrossVmExportsMd5AssemblyEqualityClaim = false,
                CompatibilityPromotion = false
            })
        );
        NativeProviderMetadataOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == NativeProviderMetadataOriginalNames.WholeRows && equal == examined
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
        if (!originalProper || !actualProper || left.Length != NativeProviderMetadataOriginalNames.ProfileCount
            || right.Length != NativeProviderMetadataOriginalNames.ProfileCount)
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
                NativeProviderMetadataOriginalNames.Rows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
