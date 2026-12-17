namespace Erlang.Compiler;

public static partial class CodeGeneration
{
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

    private static async Task<byte[]> CompileBeamFileWithParseTransformCoreAsync(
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
        sourcePath = Path.GetFullPath(sourcePath);
        var preprocessor = OpenBeamSource(
            sourcePath,
            otpLibraryDirectory,
            includeDirectories,
            buildProfile
        );
        var tokens = preprocessor.Run();
        string source = preprocessor.CombinedSource;
        int transformCount = 0;
        var parser = new Parser(source, tokens, allowBeamOnLoad: true)
        {
            AdmitParseTransform = name =>
            {
                if (name != transformModule)
                {
                    return false;
                }

                transformCount++;

                return true;
            }
        };
        ModuleDefinition module = parser.ParseModule();
        if (transformCount != 1)
        {
            throw new NotSupportedException("Exactly one explicitly selected deferred parse transform is required.");
        }

        var expressionForms = new Dictionary<Term, Expr>(ReferenceEqualityComparer.Instance);
        var metadata = BuildBeamMetadata(
            module,
            tokens,
            source,
            module.DeclaredExports.ToHashSet(),
            preprocessor,
            parser,
            buildProfile,
            prepareForms: true,
            expressionForms: expressionForms
        );
        Term input = metadata.AbstractForms
            ?? throw new NotSupportedException(BeamSourcePassDiagnostics.MissingForms);
        input = BeamParseTransformForms.RemoveDeclarations(input);
        Term output = await invokeTransform(input, cancellation).ConfigureAwait(false);
        var functions = BeamLiteralFormTransform.Import(
            module,
            input,
            output,
            expressionForms
        );
        if (metadata.TransformedDebugOptions is { } debugOptions)
        {
            var debug = Term.Tuple(Term.A("debug_info_v1"), Term.A("erl_abstract_code"),
                Term.Tuple(output, debugOptions));
            metadata = metadata with { DebugInfo = BeamOtpEtfCompression.Encode(debug, debugInfo: true) };
        }

        module = module with { DeclaredFunctions = functions, Functions = PredefinedModuleFunctions.Add(module.Name, functions) };

        return EmitParsedBeam(
            sourcePath,
            preprocessor,
            buildProfile,
            tokens,
            source,
            parser,
            module,
            metadata with { AbstractForms = output }
        );
    }
}
