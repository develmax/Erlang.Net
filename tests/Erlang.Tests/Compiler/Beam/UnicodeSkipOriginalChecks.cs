using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class UnicodeSkipOriginalChecks
{
    internal static async Task Run()
    {
        byte[] image = UnicodeSkipOriginalAccess.Resource(UnicodeSkipOriginalNames.Beam);
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(UnicodeSkipOriginalNames.Runtime),
            RuntimeModuleSelection.Beam(UnicodeSkipOriginalNames.Module, image,
                [UnicodeSkipOriginalNames.Runtime])
        ]);
        await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(selection, CancellationToken.None);
        UnicodeSkipOriginalAccess.Require(runtime.NativePrimitives.Selection == RuntimeNativePrimitives.None
            && runtime.NativePrimitives.Bindings.Count == 0
            && runtime.Modules.SourceOwner(UnicodeSkipOriginalNames.Module, UnicodeSkipOriginalNames.Run, 0) is PreparedBeamImage
            && runtime.LibrarySelection.Modules.Any(module => module.Module == UnicodeSkipOriginalNames.Module
                && module.InputSha256 == Convert.ToHexString(SHA256.HashData(image)))
            && runtime.LibrarySelection.Modules.Count == 2
            && runtime.LibrarySelection.Modules.All(module => module.Backend ==
                (module.Module == UnicodeSkipOriginalNames.Runtime ? RuntimeModuleBackend.Managed : RuntimeModuleBackend.Beam)));
        byte[] fileIoBytes = UnicodeSkipOriginalAccess.Resource(UnicodeSkipOriginalNames.FileIoImage);
        string[] fileIoDependencies = JsonSerializer.Deserialize<string[]>(
            UnicodeSkipOriginalAccess.Resource(UnicodeSkipOriginalNames.FileIoDependencies))!;
        PreparedBeamImage preparedFileIo = runtime.Modules.PrepareBeam(
            fileIoBytes, new BeamDependencySelection(fileIoDependencies)
        );
        UnicodeSkipOriginalAccess.Require(preparedFileIo.Name == UnicodeSkipOriginalNames.FileIoModule
            && preparedFileIo.NativePrimitiveExports.Count == 0
            && preparedFileIo.RegistryModuleDependencies.SetEquals(fileIoDependencies)
            && !runtime.Modules.IsModuleLoaded(UnicodeSkipOriginalNames.FileIoModule));
        string output = Path.Combine(UnicodeSkipOriginalNames.ArtifactRoot,
            Guid.NewGuid().ToString(UnicodeSkipOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var errors = new List<object>();

        async Task<(Term? Value, byte[]? Bytes)> Capture(string function, string raw, string typed)
        {
            try
            {
                Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context, UnicodeSkipOriginalNames.Module, function
                ));
                BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    UnicodeSkipOriginalNames.Runtime,
                    UnicodeSkipOriginalNames.Encode,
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
        var actualValues = await Capture(UnicodeSkipOriginalNames.Run,
            UnicodeSkipOriginalNames.ActualValues, UnicodeSkipOriginalNames.TypedActualValues);
        var actualStacks = await Capture(
            UnicodeSkipOriginalNames.Stacks,
            UnicodeSkipOriginalNames.ActualStacks,
            UnicodeSkipOriginalNames.TypedActualStacks
        );
        // Both actual guest routes settle before any passive expectation decode.
        byte[] originalValues = UnicodeSkipOriginalAccess.Resource(UnicodeSkipOriginalNames.ValuesFile);
        byte[] originalStacks = UnicodeSkipOriginalAccess.Resource(UnicodeSkipOriginalNames.StacksFile);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(originalValues);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(originalStacks);
        File.WriteAllBytes(Path.Combine(output, UnicodeSkipOriginalNames.ExpectedValues), originalValues);
        File.WriteAllBytes(Path.Combine(output, UnicodeSkipOriginalNames.ExpectedStacks), originalStacks);
        File.WriteAllText(
            Path.Combine(output, UnicodeSkipOriginalNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, UnicodeSkipOriginalNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0, equal = 0;
        if (actualValues.Value is not null)
            equal += IoPrintableOriginalComparison.Rows(
                expectedValues,
                actualValues.Value,
                UnicodeSkipOriginalNames.Run,
                UnicodeSkipOriginalNames.Rows,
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
            Path.Combine(output, UnicodeSkipOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = UnicodeSkipOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeValuesEqual = wholeValues,
                WholeStacksEqual = wholeStacks,
                WholeRawValuesEqual = rawValues,
                WholeRawStacksEqual = rawStacks,
                NativeProviders = runtime.NativePrimitives,
                OriginalFileIoImageSha256 = Convert.ToHexString(SHA256.HashData(fileIoBytes)),
                FileIoPrepared = preparedFileIo.Name,
                FileIoNativeMd5 = Convert.ToHexString(preparedFileIo.NativeMd5.ToArray()),
                FileIoDeclaredDependencies = preparedFileIo.RegistryModuleDependencies,
                FileIoPublished = runtime.Modules.IsModuleLoaded(UnicodeSkipOriginalNames.FileIoModule),
                FileIoExecutedByObserver = false,
                SourceImageSha256 = Convert.ToHexString(SHA256.HashData(image)),
                SourceImages = runtime.LibrarySelection.Modules.Select(module => new { module.Module, module.Backend, module.InputSha256 }),
                Errors = errors,
                Differences = differences,
                FrameProjection = false,
                ProfileArity = 2,
                ProfileEnvelopeRewritten = false,
                WholeFileIoServerExecutionClaim = false,
                CompatibilityPromotion = false
            })
        );
        UnicodeSkipOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == UnicodeSkipOriginalNames.WholeRows && equal == examined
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
        if (!originalProper || !actualProper || left.Length != UnicodeSkipOriginalNames.ProfileCount
            || right.Length != UnicodeSkipOriginalNames.ProfileCount)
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
                UnicodeSkipOriginalNames.Rows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
