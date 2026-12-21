using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class MessageQueueOriginalChecks
{
    internal static async Task Run()
    {
        byte[] image = MessageQueueOriginalAccess.Resource(MessageQueueOriginalNames.Beam);
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(MessageQueueOriginalNames.Runtime),
            RuntimeModuleSelection.Beam(MessageQueueOriginalNames.Module, image,
                [MessageQueueOriginalNames.Runtime])
        ]);
        await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(selection, CancellationToken.None);
        MessageQueueOriginalAccess.Require(runtime.NativePrimitives.Selection == RuntimeNativePrimitives.None
            && runtime.NativePrimitives.Bindings.Count == 0
            && runtime.Modules.SourceOwner(MessageQueueOriginalNames.Module, MessageQueueOriginalNames.Run, 0) is PreparedBeamImage
            && runtime.LibrarySelection.Modules.Any(module => module.Module == MessageQueueOriginalNames.Module
                && module.InputSha256 == Convert.ToHexString(SHA256.HashData(image)))
            && runtime.LibrarySelection.Modules.Count == 2
            && runtime.LibrarySelection.Modules.All(module => module.Backend ==
                (module.Module == MessageQueueOriginalNames.Runtime ? RuntimeModuleBackend.Managed : RuntimeModuleBackend.Beam)));
        string output = Path.Combine(MessageQueueOriginalNames.ArtifactRoot,
            Guid.NewGuid().ToString(MessageQueueOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term observedSystemDefault = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            MessageQueueOriginalNames.Runtime,
            MessageQueueOriginalNames.SystemInfo,
            Term.A(MessageQueueOriginalNames.QueueData)
        ));
        Term observedActorDefault = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            MessageQueueOriginalNames.Runtime,
            MessageQueueOriginalNames.ProcessInfo,
            context.Self,
            Term.A(MessageQueueOriginalNames.QueueData)
        ));
        MessageQueueOriginalAccess.Require(observedSystemDefault.Equals(Term.A(MessageQueueOriginalNames.OnHeap))
            && observedActorDefault.Equals(Term.Tuple(Term.A(MessageQueueOriginalNames.QueueData), Term.A(MessageQueueOriginalNames.OnHeap))));
        var errors = new List<object>();

        async Task<(Term? Value, byte[]? Bytes)> Capture(string function, string raw, string typed)
        {
            try
            {
                Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context, MessageQueueOriginalNames.Module, function
                ));
                BitString bytes = (BitString)await actor.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    MessageQueueOriginalNames.Runtime,
                    MessageQueueOriginalNames.Encode,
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
            MessageQueueOriginalNames.Run,
            MessageQueueOriginalNames.ActualValues,
            MessageQueueOriginalNames.TypedActualValues
        );
        var actualStacks = await Capture(
            MessageQueueOriginalNames.Stacks,
            MessageQueueOriginalNames.ActualStacks,
            MessageQueueOriginalNames.TypedActualStacks
        );
        // Both actual guest routes settle before any passive expectation decode.
        byte[] originalValues = MessageQueueOriginalAccess.Resource(MessageQueueOriginalNames.ValuesFile);
        byte[] originalStacks = MessageQueueOriginalAccess.Resource(MessageQueueOriginalNames.StacksFile);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(originalValues);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(originalStacks);
        File.WriteAllBytes(Path.Combine(output, MessageQueueOriginalNames.ExpectedValues), originalValues);
        File.WriteAllBytes(Path.Combine(output, MessageQueueOriginalNames.ExpectedStacks), originalStacks);
        File.WriteAllText(
            Path.Combine(output, MessageQueueOriginalNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, MessageQueueOriginalNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0, equal = 0;
        if (actualValues.Value is not null)
            equal += IoPrintableOriginalComparison.Rows(
                expectedValues,
                actualValues.Value,
                MessageQueueOriginalNames.Run,
                MessageQueueOriginalNames.Rows,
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
            Path.Combine(output, MessageQueueOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = MessageQueueOriginalNames.WholeRows,
                Examined = examined,
                Equal = equal,
                WholeValuesEqual = wholeValues,
                WholeStacksEqual = wholeStacks,
                WholeRawValuesEqual = rawValues,
                WholeRawStacksEqual = rawStacks,
                NativeProviders = runtime.NativePrimitives,
                ObservedSystemDefault = OwnedFunctionOriginalTerms.Typed(observedSystemDefault),
                ObservedActorDefault = OwnedFunctionOriginalTerms.Typed(observedActorDefault),
                DefaultPolicyForcedByTest = false,
                SourceImageSha256 = Convert.ToHexString(SHA256.HashData(image)),
                SourceImages = runtime.LibrarySelection.Modules.Select(module => new { module.Module, module.Backend, module.InputSha256 }),
                Errors = errors,
                Differences = differences,
                FrameProjection = false,
                ProfileArity = 2,
                ProfileEnvelopeRewritten = false,
                PhysicalHeapOrGcClaim = false,
                CompatibilityPromotion = false
            })
        );
        MessageQueueOriginalAccess.Require(errors.Count == 0 && differences.Count == 0
            && examined == MessageQueueOriginalNames.WholeRows && equal == examined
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
        if (!originalProper || !actualProper || left.Length != MessageQueueOriginalNames.ProfileCount
            || right.Length != MessageQueueOriginalNames.ProfileCount)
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
                MessageQueueOriginalNames.Rows,
                differences,
                ref examined
            );
        }

        return equal;
    }
}
