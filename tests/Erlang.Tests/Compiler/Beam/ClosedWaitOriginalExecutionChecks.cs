using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class ClosedWaitOriginalExecutionChecks
{
    internal static async Task Run()
    {
        byte[] image = ClosedWaitOriginalAccess.Resource(ClosedWaitOriginalExecutionNames.Beam);
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(ClosedWaitOriginalExecutionNames.Runtime),
            RuntimeModuleSelection.Beam(ClosedWaitOriginalExecutionNames.Module, image,
                [ClosedWaitOriginalExecutionNames.Runtime])
        ]);
        await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(selection, CancellationToken.None);
        ClosedWaitOriginalAccess.Require(runtime.NativePrimitives.Selection == RuntimeNativePrimitives.None
            && runtime.NativePrimitives.Bindings.Count == 0
            && runtime.Modules.SourceOwner(ClosedWaitOriginalExecutionNames.Module, ClosedWaitOriginalExecutionNames.Run, 0) is PreparedBeamImage
            && runtime.LibrarySelection.Modules.Any(module => module.Module == ClosedWaitOriginalExecutionNames.Module
                && module.InputSha256 == Convert.ToHexString(SHA256.HashData(image)))
            && runtime.LibrarySelection.Modules.Count == 2
            && runtime.LibrarySelection.Modules.All(module => module.Backend ==
                (module.Module == ClosedWaitOriginalExecutionNames.Runtime ? RuntimeModuleBackend.Managed : RuntimeModuleBackend.Beam)));
        string output = Path.Combine(ClosedWaitOriginalExecutionNames.ArtifactRoot,
            Guid.NewGuid().ToString(ClosedWaitOriginalExecutionNames.GuidFormat));
        Directory.CreateDirectory(output);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var errors = new List<object>();
        var baselineProcesses = runtime.ProcessSnapshot().ToHashSet();

        async Task<(Term? Value, byte[]? Bytes)> Capture(string function, string raw, string typed)
        {
            try
            {
                Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context, ClosedWaitOriginalExecutionNames.Module, function
                ));
                BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    ClosedWaitOriginalExecutionNames.Runtime,
                    ClosedWaitOriginalExecutionNames.Encode,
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
            ClosedWaitOriginalExecutionNames.Run,
            ClosedWaitOriginalExecutionNames.ActualValues,
            ClosedWaitOriginalExecutionNames.TypedActualValues
        );
        var actualStacks = await Capture(
            ClosedWaitOriginalExecutionNames.Stacks,
            ClosedWaitOriginalExecutionNames.ActualStacks,
            ClosedWaitOriginalExecutionNames.TypedActualStacks
        );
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
        byte[] originalValues = ClosedWaitOriginalAccess.Resource(ClosedWaitOriginalExecutionNames.ValuesFile);
        byte[] originalStacks = ClosedWaitOriginalAccess.Resource(ClosedWaitOriginalExecutionNames.StacksFile);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(originalValues);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(originalStacks);
        File.WriteAllBytes(Path.Combine(output, ClosedWaitOriginalExecutionNames.ExpectedValues), originalValues);
        File.WriteAllBytes(Path.Combine(output, ClosedWaitOriginalExecutionNames.ExpectedStacks), originalStacks);
        File.WriteAllText(
            Path.Combine(output, ClosedWaitOriginalExecutionNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, ClosedWaitOriginalExecutionNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0, equal = 0;
        if (actualValues.Value is not null)
            equal += IoPrintableOriginalComparison.Rows(
                expectedValues,
                actualValues.Value,
                ClosedWaitOriginalExecutionNames.Run,
                ClosedWaitOriginalExecutionNames.Rows,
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
            Path.Combine(output, ClosedWaitOriginalExecutionNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = ClosedWaitOriginalExecutionNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeValuesEqual = wholeValues,
                WholeStacksEqual = wholeStacks,
                WholeRawValuesEqual = rawValues,
                WholeRawStacksEqual = rawStacks,
                NativeProviders = nativeSnapshot,
                SourceImageSha256 = Convert.ToHexString(SHA256.HashData(image)),
                SourceImages = selectedImages,
                Errors = errors,
                NoGuestChildrenRemain = noGuestChildrenRemain,
                ActorMailboxEmpty = actorMailboxEmpty,
                Differences = differences,
                FrameProjection = false,
                ProfileArity = 2,
                ProfileEnvelopeRewritten = false,
                WholeInetExecutionClaim = false,
                CompatibilityPromotion = false
            })
        );
        ClosedWaitOriginalAccess.Require(noGuestChildrenRemain && actorMailboxEmpty
            && errors.Count == 0 && differences.Count == 0
            && examined == ClosedWaitOriginalExecutionNames.WholeRows && equal == examined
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
        if (!originalProper || !actualProper || left.Length != ClosedWaitOriginalExecutionNames.ProfileCount
            || right.Length != ClosedWaitOriginalExecutionNames.ProfileCount)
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
                ClosedWaitOriginalExecutionNames.Rows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
