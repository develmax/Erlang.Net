using Erlang;
using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class RegexNativeOriginalChecks
{
    internal static Task Whole() => Compare(RegexNativeOriginalNames.Suite);

    private static async Task Compare(LibraryDependencyOriginalSuite suite)
    {
        string output = Path.Combine(RegexNativeOriginalNames.ArtifactRoot, suite.Prefix,
            Guid.NewGuid().ToString(RegexNativeOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        var errors = new List<object>();
        var differences = new List<object>();
        await using ProcessRuntime runtime = await Start(suite);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        // Both actual routes run and are retained before any original comparison is attempted.
        Term? actualValues = await Capture(
            runtime,
            actor,
            suite,
            LibraryDependencyOriginalNames.Run,
            output,
            RegexNativeOriginalNames.ActualValues,
            RegexNativeOriginalNames.TypedValues,
            errors
        );
        Term? actualStacks = await Capture(
            runtime,
            actor,
            suite,
            LibraryDependencyOriginalNames.Stacks,
            output,
            RegexNativeOriginalNames.ActualStacks,
            RegexNativeOriginalNames.TypedStacks,
            errors
        );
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
        byte[] originalValueBytes = RegexNativeOriginalAccess.Read(suite.Prefix + LibraryDependencyOriginalNames.ValueSuffix);
        byte[] originalStackBytes = RegexNativeOriginalAccess.Read(suite.Prefix + LibraryDependencyOriginalNames.StackSuffix);
        // Pure decode AFTER guest capture: expected terms cannot change this runtime's node roots/state.
        Term originalValues = ExternalTermFormat.Decode(originalValueBytes);
        Term originalStacks = ExternalTermFormat.Decode(originalStackBytes);
        File.WriteAllBytes(Path.Combine(output, RegexNativeOriginalNames.ExpectedValues), originalValueBytes);
        File.WriteAllBytes(Path.Combine(output, RegexNativeOriginalNames.ExpectedStacks), originalStackBytes);
        File.WriteAllText(
            Path.Combine(output, RegexNativeOriginalNames.ExpectedTypedValues),
            JsonSerializer.Serialize(IoPrintableOriginalTerms.Typed(originalValues))
        );
        File.WriteAllText(
            Path.Combine(output, RegexNativeOriginalNames.ExpectedTypedStacks),
            JsonSerializer.Serialize(IoPrintableOriginalTerms.Typed(originalStacks))
        );
        int examined = 0, equal = 0;
        if (actualValues is not null)
            equal += EtsKernelOriginalComparison.Rows(
                originalValues,
                actualValues,
                RegexNativeOriginalNames.ValuesScope,
                suite.Rows,
                differences,
                ref examined
            );
        if (actualStacks is not null)
            equal += EtsKernelOriginalComparison.Profiles(
                originalStacks,
                actualStacks,
                suite.Rows,
                differences,
                ref examined
            );
        bool valuesEqual = actualValues is not null && originalValues.Equals(actualValues);
        bool stacksEqual = actualStacks is not null && originalStacks.Equals(actualStacks);
        bool rawValuesEqual = actualValues is not null && originalValueBytes.AsSpan().SequenceEqual(ExternalTermFormat.Encode(actualValues));
        bool rawStacksEqual = actualStacks is not null && originalStackBytes.AsSpan().SequenceEqual(ExternalTermFormat.Encode(actualStacks));
        File.WriteAllText(
            Path.Combine(output, RegexNativeOriginalNames.Receipt),
            JsonSerializer.Serialize(new
            {
                Mode = suite.Prefix,
                RuntimeSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(ProcessRuntime).Assembly.Location))),
                SourceImageSha256 = Convert.ToHexString(SHA256.HashData(RegexNativeOriginalAccess.Read(suite.Observer + LibraryDependencyOriginalNames.Beam))),
                ExpectedCompleteOutcomeRows = RegexNativeOriginalNames.CompleteRows,
                ExaminedCompleteOutcomeRows = examined,
                WholeTypedEqualRows = equal,
                WholeValuesTermEqual = valuesEqual,
                WholeStacksTermEqual = stacksEqual,
                WholeValuesRawEqual = rawValuesEqual,
                WholeStacksRawEqual = rawStacksEqual,
                OriginalValuesSha256 = Convert.ToHexString(SHA256.HashData(originalValueBytes)),
                OriginalStacksSha256 = Convert.ToHexString(SHA256.HashData(originalStackBytes)),
                ActualValuesSha256 = actualValues is null ? null : Convert.ToHexString(SHA256.HashData(ExternalTermFormat.Encode(actualValues))),
                ActualStacksSha256 = actualStacks is null ? null : Convert.ToHexString(SHA256.HashData(ExternalTermFormat.Encode(actualStacks))),
                Differences = differences,
                CaptureErrors = errors,
                FrameFieldsProjected = false,
                ApiCompatibilityPromotion = false,
                OriginalRe8ImageLoaded = false,
                ExplicitIsolatedOwnerBoundNativeBodies = RegexNativeOriginalNames.NativeBodies
            })
        );
        if (errors.Count != 0 || differences.Count != 0 || examined != RegexNativeOriginalNames.CompleteRows ||
            equal != RegexNativeOriginalNames.CompleteRows || !valuesEqual || !stacksEqual || !rawValuesEqual || !rawStacksEqual)
            throw new InvalidOperationException(RegexNativeOriginalNames.Failure);
    }

    // Explicit isolated native subset experiment. The complete original re8
    // image retains its native primitive admission requirements.
    private static async Task<ProcessRuntime> Start(LibraryDependencyOriginalSuite suite)
    {
        var runtime = new ProcessRuntime();
        try
        {
            await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, RegexNativeAccess.Admission());
            await runtime.InitializeModulesAsync(Erlang.Otp.OtpModules.Register);
            var dependencies = new BeamDependencySelection([RegexNativeOriginalNames.Module,
                RegexNativeOriginalNames.Erlang, suite.Observer]);
            await PreparedBeamFixtureImages.PrepareAndPublishAsync(
                runtime,
                [RegexNativeOriginalAccess.Read(suite.Observer + LibraryDependencyOriginalNames.Beam)],
                dependencies,
                (registry, images) =>
                {
                    PreparedBeamImage image = images.Single();
                    if (registry.PublishPreparedBeam([image]).Status != BeamPublicationStatus.Published ||
                        !ReferenceEquals(registry.SourceOwner(suite.Observer, LibraryDependencyOriginalNames.Run, 0), image))
                        throw new InvalidOperationException(RegexNativeOriginalNames.Failure);
                }
            );

            return runtime;
        }
        catch
        {
            await runtime.DisposeAsync();
            throw;
        }
    }

    private static async Task<Term?> Capture(
        ProcessRuntime runtime,
        RuntimeNodeFoundationHostActor actor,
        LibraryDependencyOriginalSuite suite,
        string function,
        string output,
        string etfFile,
        string typedFile,
        List<object> errors
    )
    {
        Term actual;
        try
        {
            actual = await actor.InvokeAsync(async context => await runtime.Modules.Call(context, suite.Observer, function))
                .WaitAsync(LibraryDependencyOriginalNames.Deadline);
        }
        catch (Exception error)
        {
            errors.Add(new
            {
                Route = function,
                Error = error.ToString(),
                ErlangClass = (error as ErlangException)?.ExceptionClass,
                CompleteReason = error is ErlangException failure ? IoPrintableOriginalTerms.Typed(failure.Reason) : null,
                CompleteTrace = error is ErlangException trace ? IoPrintableOriginalTerms.Typed(trace.StackTraceTerm) : null
            });

            return null;
        }
        try
        {
            File.WriteAllBytes(Path.Combine(output, etfFile), ExternalTermFormat.Encode(actual));
            File.WriteAllText(Path.Combine(output, typedFile), JsonSerializer.Serialize(IoPrintableOriginalTerms.Typed(actual)));
        }
        catch (Exception error)
        {
            errors.Add(new { Route = function, RetentionError = error.ToString() });
        }

        return actual;
    }
}
