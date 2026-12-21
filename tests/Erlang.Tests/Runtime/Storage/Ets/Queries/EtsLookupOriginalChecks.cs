using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class EtsLookupOriginalChecks
{
    internal static async Task Run()
    {
        byte[] image = EtsLookupOriginalAccess.Resource(EtsLookupOriginalNames.Beam);
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(EtsLookupOriginalNames.Runtime),
            RuntimeModuleSelection.Managed(EtsLookupOriginalNames.Binary),
            RuntimeModuleSelection.Beam(EtsLookupOriginalNames.Module, image,
                [EtsLookupOriginalNames.Runtime, EtsLookupOriginalNames.Binary])
        ]);
        bool missingProviderRefused = false;
        try
        {
            await using var missing = await ProcessRuntime.CreateAsync(selection, CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            missingProviderRefused = true;
        }
        EtsLookupOriginalAccess.Require(missingProviderRefused);
        await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(
            selection, RuntimeNativePrimitives.EtsStorageCore, CancellationToken.None
        );
        EtsLookupOriginalAccess.Require(runtime.NativePrimitives.Selection == RuntimeNativePrimitives.EtsStorageCore
            && runtime.NativePrimitives.Bindings.Count == EtsLookupOriginalNames.NativeBodies
            && runtime.NativePrimitives.Bindings.All(binding => binding.Module == EtsLookupOriginalNames.Ets
                && runtime.Modules.SourceOwner(binding.Module, binding.Function, binding.Arity) is null)
            && runtime.Modules.SourceOwner(EtsLookupOriginalNames.Module, EtsLookupOriginalNames.Run, 0) is PreparedBeamImage
            && runtime.LibrarySelection.Modules.Any(module => module.Module == EtsLookupOriginalNames.Module
                && module.InputSha256 == Convert.ToHexString(SHA256.HashData(image)))
            && runtime.LibrarySelection.Modules.Count == 3
            && runtime.LibrarySelection.Modules.All(module => module.Backend ==
                (module.Module == EtsLookupOriginalNames.Module ? RuntimeModuleBackend.Beam : RuntimeModuleBackend.Managed)));
        string output = Path.Combine(EtsLookupOriginalNames.ArtifactRoot,
            Guid.NewGuid().ToString(EtsLookupOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var errors = new List<object>();

        async Task<(Term? Value, byte[]? Bytes)> Capture(string function, string raw, string typed)
        {
            try
            {
                Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context, EtsLookupOriginalNames.Module, function
                ));
                BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    EtsLookupOriginalNames.Runtime,
                    EtsLookupOriginalNames.Encode,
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
        var actualValues = await Capture(EtsLookupOriginalNames.Run,
            EtsLookupOriginalNames.ActualValues, EtsLookupOriginalNames.TypedActualValues);
        var actualStacks = await Capture(EtsLookupOriginalNames.Stacks,
            EtsLookupOriginalNames.ActualStacks, EtsLookupOriginalNames.TypedActualStacks);
        // Both actual guest routes settle before any passive expectation decode.
        byte[] originalValues = EtsLookupOriginalAccess.Resource(EtsLookupOriginalNames.ValuesFile);
        byte[] originalStacks = EtsLookupOriginalAccess.Resource(EtsLookupOriginalNames.StacksFile);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(originalValues);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(originalStacks);
        File.WriteAllBytes(Path.Combine(output, EtsLookupOriginalNames.ExpectedValues), originalValues);
        File.WriteAllBytes(Path.Combine(output, EtsLookupOriginalNames.ExpectedStacks), originalStacks);
        File.WriteAllText(
            Path.Combine(output, EtsLookupOriginalNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, EtsLookupOriginalNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0, equal = 0;
        if (actualValues.Value is not null)
            equal += IoPrintableOriginalComparison.Rows(
                expectedValues,
                actualValues.Value,
                EtsLookupOriginalNames.Run,
                EtsLookupOriginalNames.Rows,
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
            Path.Combine(output, EtsLookupOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = EtsLookupOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeValuesEqual = wholeValues,
                WholeStacksEqual = wholeStacks,
                WholeRawValuesEqual = rawValues,
                WholeRawStacksEqual = rawStacks,
                MissingProviderRefused = missingProviderRefused,
                NativeProviders = runtime.NativePrimitives,
                SourceImageSha256 = Convert.ToHexString(SHA256.HashData(image)),
                SourceImages = runtime.LibrarySelection.Modules.Select(module => new { module.Module, module.Backend, module.InputSha256 }),
                Errors = errors,
                Differences = differences,
                FrameProjection = false,
                ProfileArity = 2,
                ProfileEnvelopeRewritten = false,
                WholeEts51Claim = false,
                ManagedBinaryExplicitlySelected = true,
                ZeroHeaderProjectionNativeCompared = false,
                FullLookupElementContractClaim = false,
                CompatibilityPromotion = false
            })
        );
        EtsLookupOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == EtsLookupOriginalNames.WholeRows && equal == examined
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
        if (!originalProper || !actualProper || left.Length != EtsLookupOriginalNames.ProfileCount
            || right.Length != EtsLookupOriginalNames.ProfileCount)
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
                EtsLookupOriginalNames.Rows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
