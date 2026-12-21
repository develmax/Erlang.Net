using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class NativeProviderConsumerChecks
{
    internal static async Task Run()
    {
        string output = Path.Combine(NativeProviderNames.ArtifactRoot, Guid.NewGuid().ToString(NativeProviderNames.GuidFormat));
        Directory.CreateDirectory(output);
        string[] modules = [NativeProviderNames.Subject, NativeProviderNames.Observer];
        foreach (string module in modules)
            File.WriteAllBytes(
                Path.Combine(output, module + NativeProviderNames.Beam),
                NativeProviderAccess.Resource(module + NativeProviderNames.Beam)
            );
        var document = new RuntimeLibraryManifestDocument(
            RuntimeLibraryManifest.CurrentVersion,
            modules.Select(module =>
            new RuntimeLibraryManifestModule(
                module,
                RuntimeModuleBackend.Beam,
                module + NativeProviderNames.Beam,
                Convert.ToHexString(SHA256.HashData(NativeProviderAccess.Resource(module + NativeProviderNames.Beam))),
                module == NativeProviderNames.Observer
                    ? [NativeProviderNames.Subject, NativeProviderNames.RuntimeModule]
                    : [NativeProviderNames.RuntimeModule]
            )).Append(new RuntimeLibraryManifestModule(
                NativeProviderNames.RuntimeModule,
                RuntimeModuleBackend.Managed,
                null,
                null,
                []
            )).ToArray()
        );
        string manifest = Path.Combine(output, RuntimeLibraryManifest.FileName);
        File.WriteAllText(manifest, JsonSerializer.Serialize(document, RuntimeLibraryManifest.SerializationOptions));
        RuntimeLibrarySelection selection = RuntimeLibraryManifest.Load(manifest);
        bool noProviderRefused = false, missingEtsRefused = false;
        try
        {
            await using var missing = await ProcessRuntime.CreateAsync(selection, CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            noProviderRefused = true;
        }
        try
        {
            await using var partial = await ProcessRuntime.CreateAsync(selection, RuntimeNativePrimitives.PersistentTermCore, CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            missingEtsRefused = true;
        }
        NativeProviderAccess.Require(noProviderRefused && missingEtsRefused);
        await using var runtime = await ProcessRuntime.CreateAsync(selection, NativeProviderNames.Providers, CancellationToken.None);
        NativeProviderAccess.Both(runtime);
        NativeProviderAccess.Require(runtime.LibrarySelection.Modules.Count == modules.Length + 1
            && runtime.LibrarySelection.Modules.All(module => module.Backend ==
                (module.Module == NativeProviderNames.RuntimeModule ? RuntimeModuleBackend.Managed : RuntimeModuleBackend.Beam)));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term actualValues = await actor.InvokeAsync(async context => await runtime.Modules.Call(context,
            NativeProviderNames.Observer, NativeProviderNames.Run));
        BitString actualValueBytes = await NativeProviderAccess.Encode(runtime, actor, actualValues);
        File.WriteAllBytes(Path.Combine(output, NativeProviderNames.ActualValues), actualValueBytes.ToArray());
        Term actualStacks = await actor.InvokeAsync(async context => await runtime.Modules.Call(context,
            NativeProviderNames.Observer, NativeProviderNames.RunStacks));
        BitString actualStackBytes = await NativeProviderAccess.Encode(runtime, actor, actualStacks);
        File.WriteAllBytes(Path.Combine(output, NativeProviderNames.ActualStacks), actualStackBytes.ToArray());
        // Decode expectations only after both actual guest routes and encoders settled.
        byte[] expectedValueBytes = NativeProviderAccess.Resource(NativeProviderNames.Values);
        byte[] expectedStackBytes = NativeProviderAccess.Resource(NativeProviderNames.Stacks);
        Term expectedValues = OwnedFunctionOriginalTerms.Decode(expectedValueBytes);
        Term expectedStacks = OwnedFunctionOriginalTerms.Decode(expectedStackBytes);
        File.WriteAllBytes(Path.Combine(output, NativeProviderNames.ExpectedValues), expectedValueBytes);
        File.WriteAllBytes(Path.Combine(output, NativeProviderNames.ExpectedStacks), expectedStackBytes);
        File.WriteAllText(
            Path.Combine(output, NativeProviderNames.TypedActualValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(actualValues))
        );
        File.WriteAllText(
            Path.Combine(output, NativeProviderNames.TypedActualStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(actualStacks))
        );
        File.WriteAllText(
            Path.Combine(output, NativeProviderNames.TypedExpectedValues),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedValues))
        );
        File.WriteAllText(
            Path.Combine(output, NativeProviderNames.TypedExpectedStacks),
            JsonSerializer.Serialize(OwnedFunctionOriginalTerms.Typed(expectedStacks))
        );
        var differences = new List<object>();
        int examined = 0;
        int equal = IoPrintableOriginalComparison.Rows(
            expectedValues,
            actualValues,
            NativeProviderNames.Run,
            NativeProviderNames.ConsumerValueRows,
            differences,
            ref examined
        );
        equal += IoPrintableOriginalComparison.Profiles(
            expectedStacks,
            actualStacks,
            NativeProviderNames.ConsumerValueRows,
            differences,
            ref examined
        );
        bool rawValues = expectedValueBytes.AsSpan().SequenceEqual(actualValueBytes.ToArray());
        bool rawStacks = expectedStackBytes.AsSpan().SequenceEqual(actualStackBytes.ToArray());
        bool wholeValues = expectedValues.Equals(actualValues), wholeStacks = expectedStacks.Equals(actualStacks);
        File.WriteAllText(
            Path.Combine(output, NativeProviderNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Expected = NativeProviderNames.ConsumerWholeRows,
                Examined = examined,
                TypedEqualRows = equal,
                WholeValuesEqual = wholeValues,
                WholeStacksEqual = wholeStacks,
                WholeRawValuesEqual = rawValues,
                WholeRawStacksEqual = rawStacks,
                ActualNativeProviders = runtime.NativePrimitives,
                SourceImages = runtime.LibrarySelection.Modules.Select(module => new { module.Module, module.Backend, module.InputSha256 }),
                Differences = differences,
                OriginalAll23PersistentCohortReplaced = false,
                FrameProjection = false,
                CompatibilityPromotion = false
            })
        );
        NativeProviderAccess.Require(examined == NativeProviderNames.ConsumerWholeRows && equal == examined
            && differences.Count == 0 && wholeValues && wholeStacks && rawValues && rawStacks);
    }
}
