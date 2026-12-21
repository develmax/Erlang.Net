using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class EtsConcurrencyOriginalChecks
{
    internal static async Task Run()
    {
        byte[] image = EtsConcurrencyOriginalAccess.Resource(EtsConcurrencyOriginalNames.Beam);
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(EtsConcurrencyOriginalNames.Runtime),
            RuntimeModuleSelection.Beam(EtsConcurrencyOriginalNames.Module, image,
                [EtsConcurrencyOriginalNames.Runtime])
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
        EtsConcurrencyOriginalAccess.Require(missingProviderRefused);
        await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(
            selection, RuntimeNativePrimitives.EtsStorageCore, CancellationToken.None
        );
        EtsConcurrencyOriginalAccess.Require(runtime.NativePrimitives.Selection == RuntimeNativePrimitives.EtsStorageCore
            && runtime.NativePrimitives.Bindings.Count == EtsConcurrencyOriginalNames.NativeBodies
            && runtime.NativePrimitives.Bindings.All(binding => binding.Module == EtsConcurrencyOriginalNames.Ets
                && runtime.Modules.SourceOwner(binding.Module, binding.Function, binding.Arity) is null)
            && runtime.Modules.SourceOwner(EtsConcurrencyOriginalNames.Module, EtsConcurrencyOriginalNames.Run, 0) is PreparedBeamImage
            && runtime.LibrarySelection.Modules.Any(module => module.Module == EtsConcurrencyOriginalNames.Module
                && module.InputSha256 == Convert.ToHexString(SHA256.HashData(image)))
            && runtime.LibrarySelection.Modules.Count == 2
            && runtime.LibrarySelection.Modules.All(module => module.Backend ==
                (module.Module == EtsConcurrencyOriginalNames.Runtime ? RuntimeModuleBackend.Managed : RuntimeModuleBackend.Beam)));
        string output = Path.Combine(EtsConcurrencyOriginalNames.ArtifactRoot,
            Guid.NewGuid().ToString(EtsConcurrencyOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var errors = new List<object>();

        async Task<(Term? Value, byte[]? Bytes)> Capture(string function, string raw, string typed)
        {
            try
            {
                Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context, EtsConcurrencyOriginalNames.Module, function
                ));
                BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    EtsConcurrencyOriginalNames.Runtime,
                    EtsConcurrencyOriginalNames.Encode,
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
            EtsConcurrencyOriginalNames.Run,
            EtsConcurrencyOriginalNames.ActualValues,
            EtsConcurrencyOriginalNames.TypedActualValues
        );
        var actualStacks = await Capture(
            EtsConcurrencyOriginalNames.Stacks,
            EtsConcurrencyOriginalNames.ActualStacks,
            EtsConcurrencyOriginalNames.TypedActualStacks
        );
        // Both actual guest routes settle before any passive expectation decode.
        byte[] originalValues = EtsConcurrencyOriginalAccess.Resource(EtsConcurrencyOriginalNames.ValuesFile);
        byte[] originalStacks = EtsConcurrencyOriginalAccess.Resource(EtsConcurrencyOriginalNames.StacksFile);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(originalValues);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(originalStacks);
        File.WriteAllBytes(Path.Combine(output, EtsConcurrencyOriginalNames.ExpectedValues), originalValues);
        File.WriteAllBytes(Path.Combine(output, EtsConcurrencyOriginalNames.ExpectedStacks), originalStacks);
        File.WriteAllText(
            Path.Combine(output, EtsConcurrencyOriginalNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, EtsConcurrencyOriginalNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0, equal = 0;
        if (actualValues.Value is not null)
            equal += IoPrintableOriginalComparison.Rows(
                expectedValues,
                actualValues.Value,
                EtsConcurrencyOriginalNames.Run,
                EtsConcurrencyOriginalNames.Rows,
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
            Path.Combine(output, EtsConcurrencyOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = EtsConcurrencyOriginalNames.WholeRows,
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
                InfoOrPhysicalLockPerformanceClaim = false,
                CompatibilityPromotion = false
            })
        );
        EtsConcurrencyOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == EtsConcurrencyOriginalNames.WholeRows && equal == examined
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
        if (!originalProper || !actualProper || left.Length != EtsConcurrencyOriginalNames.ProfileCount
            || right.Length != EtsConcurrencyOriginalNames.ProfileCount)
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
                EtsConcurrencyOriginalNames.Rows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
