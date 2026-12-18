namespace Erlang.Compiler;

public static partial class CodeGeneration
{
    /// <summary>
    /// Compile with trusted BEAM transforms resolved from the supplied directories in search order.
    /// Providers execute build-time code. An empty path preserves the built-in transform set.
    /// </summary>
    public static async Task<byte[]> CompileBeamFileWithCodePathAsync(
        string sourcePath,
        IReadOnlyList<string> codePath,
        string? otpLibraryDirectory = null,
        IReadOnlyList<string>? includeDirectories = null,
        BeamReleaseBuildProfile? buildProfile = null,
        CancellationToken cancellation = default
    )
    {
        ArgumentNullException.ThrowIfNull(codePath);
        cancellation.ThrowIfCancellationRequested();
        await using var host = new BeamTransformCodePath(
            codePath,
            cancellation,
            buildProfile?.UseManagedCompilerForTransforms == true
        );

        return await CompileWithTransformsAsync(
            sourcePath,
            otpLibraryDirectory,
            includeDirectories,
            buildProfile,
            null,
            host.Invoke,
            cancellation
        ).ConfigureAwait(false);
    }

    /// <summary>Runs one explicitly selected build-time BEAM transform before direct emission.</summary>
    public static Task<byte[]> CompileBeamFileWithParseTransformAsync(
        string sourcePath,
        BeamReleaseBuildProfile buildProfile,
        RuntimeLibrarySelection selection,
        string transformModule,
        Term transformOptions,
        RuntimeNativePrimitives nativePrimitives,
        string? otpLibraryDirectory = null,
        IReadOnlyList<string>? includeDirectories = null,
        CancellationToken cancellation = default
    )
        => CompileBeamFileWithParseTransformCoreAsync(
            sourcePath,
            buildProfile,
            transformModule,
            (input, deadline) => BeamParseTransformRunner.InvokeAsync(
                selection,
                transformModule,
                input,
                transformOptions,
                nativePrimitives,
                deadline
            ),
            otpLibraryDirectory,
            includeDirectories,
            cancellation
        );

    // Boot composition is explicit. Never auto-load or replace a transform.
    internal static Task<byte[]> CompileBeamFileWithPreparedParseTransformAsync(
        string sourcePath,
        BeamReleaseBuildProfile buildProfile,
        ProcessRuntime host,
        PreparedBeamImage transformer,
        Term transformOptions,
        string? otpLibraryDirectory = null,
        IReadOnlyList<string>? includeDirectories = null,
        CancellationToken cancellation = default
    )
    {
        ArgumentNullException.ThrowIfNull(transformer);

        return CompileBeamFileWithParseTransformCoreAsync(
            sourcePath,
            buildProfile,
            transformer.Name,
            (input, deadline) => BeamParseTransformRunner.InvokePreparedAsync(
                host,
                transformer,
                input,
                transformOptions,
                deadline
            ),
            otpLibraryDirectory,
            includeDirectories,
            cancellation
        );
    }

    private static Task<byte[]> CompileBeamFileWithParseTransformCoreAsync(
        string sourcePath,
        BeamReleaseBuildProfile buildProfile,
        string transformModule,
        Func<Term, CancellationToken, Task<Term>> invokeTransform,
        string? otpLibraryDirectory,
        IReadOnlyList<string>? includeDirectories,
        CancellationToken cancellation
    )
    {
        ArgumentNullException.ThrowIfNull(buildProfile);

        return CompileWithTransformsAsync(
            sourcePath,
            otpLibraryDirectory,
            includeDirectories,
            buildProfile,
            transformModule,
            (_, forms, _) => invokeTransform(forms, cancellation),
            cancellation
        );
    }
}
