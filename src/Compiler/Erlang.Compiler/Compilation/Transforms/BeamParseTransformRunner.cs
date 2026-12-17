namespace Erlang.Compiler;

internal static class BeamParseTransformRunner
{
    private const string EntryPoint = CompilerOptionNames.ParseTransform;

    internal static async Task<Term> InvokeAsync(
        RuntimeLibrarySelection selection,
        string module,
        Term forms,
        Term options,
        RuntimeNativePrimitives nativePrimitives,
        CancellationToken cancellation
    )
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentException.ThrowIfNullOrWhiteSpace(module);
        ArgumentNullException.ThrowIfNull(forms);
        ArgumentNullException.ThrowIfNull(options);
        if (!selection.Modules.Any(choice => choice.Module == module && choice.Backend == RuntimeModuleBackend.Beam))
        {
            throw new ArgumentException(CodeGenerationDiagnostics.ParseTransformRequiresBeam(module), nameof(selection));
        }

        await using var runtime = await ProcessRuntime.CreateAsync(selection, nativePrimitives, cancellation)
            .ConfigureAwait(false);
        var image = runtime.Modules.SourceOwner(module, EntryPoint, 2) as PreparedBeamImage
            ?? throw new InvalidOperationException(CodeGenerationDiagnostics.ParseTransformRequiresBeam(module));

        return await InvokePreparedAsync(
            runtime,
            image,
            forms,
            options,
            cancellation
        )
            .ConfigureAwait(false);
    }

    internal static async Task<Term> InvokePreparedAsync(
        ProcessRuntime runtime,
        PreparedBeamImage image,
        Term forms,
        Term options,
        CancellationToken cancellation
    )
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(forms);
        ArgumentNullException.ThrowIfNull(options);
        cancellation.ThrowIfCancellationRequested();
        string module = image.Name;

        void RequireExpectedImage()
        {
            if (!ReferenceEquals(runtime.Modules.SourceOwner(module, EntryPoint, 2), image))
                throw new InvalidOperationException(CodeGenerationDiagnostics.ParseTransformRequiresBeam(module));
        }

        RequireExpectedImage();
        var result = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle worker = runtime.Spawn(async context =>
        {
            try
            {
                RequireExpectedImage();
                Term value = await InvokeInContextAsync(
                    runtime,
                    context,
                    module,
                    forms,
                    options,
                    RequireExpectedImage
                );
                RequireExpectedImage();
                result.TrySetResult(value);
            }
            catch (Exception error) when (error is not IOwnedControlTransfer506 and not OperationCanceledException)
            {
                result.TrySetException(error);
                _ = result.Task.Exception;
            }

            return Nil.Value;
        });

        Term reason = await worker.Completion.WaitAsync(cancellation).ConfigureAwait(false);
        if (!reason.Equals(Term.A(ProcessExitReasons.Normal)))
        {
            throw new ErlangException(reason, ErlangExceptionClasses.Exit);
        }

        if (!result.Task.IsCompleted)
        {
            throw new InvalidOperationException(CodeGenerationDiagnostics.ParseTransformDidNotReturn(module));
        }

        return await result.Task.ConfigureAwait(false);
    }

    // Run the optional callback and the transform in the same Erlang process.
    // An explicitly selected image retains ownership across both callbacks.
    internal static async Task<Term> InvokeInContextAsync(
        ProcessRuntime runtime,
        ProcessContext context,
        string module,
        Term forms,
        Term options,
        Action? verify = null
    )
    {
        if (runtime.Modules.HasExport(module, CompilerOptionNames.ParseTransformInfo, 0))
        {
            Term info = await runtime.Modules.Call(context, module, CompilerOptionNames.ParseTransformInfo);
            verify?.Invoke();
            forms = await Passes.BeamPassCompiler.PrepareTransformInputAsync(forms, info);
            verify?.Invoke();
        }

        return await runtime.Modules.Call(
            context,
            module,
            EntryPoint,
            forms,
            options
        );
    }
}
