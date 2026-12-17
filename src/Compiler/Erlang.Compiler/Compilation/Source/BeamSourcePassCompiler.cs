namespace Erlang.Compiler;

/// <summary>Build-time host for explicitly selected managed parse transforms.
/// Only transformed forms cross the host boundary. The compiler emits every chunk.</summary>
public sealed class BeamSourcePassCompiler : IAsyncDisposable
{
    private readonly ProcessRuntime runtime;

    private BeamSourcePassCompiler(ProcessRuntime runtime) => this.runtime = runtime;

    public static async Task<BeamSourcePassCompiler> CreateAsync(
        IEnumerable<ModuleDefinition> passModules,
        CancellationToken cancellation = default
    )
    {
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed("ets"),
            RuntimeModuleSelection.Managed("lists"),
            RuntimeModuleSelection.Managed("unicode_util"),
            RuntimeModuleSelection.Managed("unicode", ["lists", "unicode_util"])
        ]);
        ProcessRuntime runtime = await ProcessRuntime.CreateAsync(
            selection,
            RuntimeNativePrimitives.PersistentTermCore | RuntimeNativePrimitives.InternalScalars413,
            cancellation
        );
        var compiler = new BeamSourcePassCompiler(runtime);
        try
        {
            compiler.RegisterHostServices();
            foreach (ModuleDefinition module in passModules)
            {
                cancellation.ThrowIfCancellationRequested();
                compiler.RegisterModule(module with { UsesHostPassBindings = true });
            }

            return compiler;
        }
        catch
        {
            await compiler.DisposeAsync();
            throw;
        }
    }

    public Task<byte[]> CompileFileAsync(
        string sourcePath,
        string? otpLibraryDirectory,
        IReadOnlyList<string>? includeDirectories,
        BeamReleaseBuildProfile profile,
        CancellationToken cancellation = default
    ) => CodeGeneration.CompileWithTransformsAsync(
        sourcePath,
        otpLibraryDirectory,
        includeDirectories,
        profile,
        null,
        (module, forms, options) => runtime.Modules.HasExport(module, CompilerOptionNames.ParseTransform, 2)
            ? InvokeAsync(
                module,
                forms,
                options,
                cancellation
            )
            : null,
        cancellation
    );

    private async Task<Term> InvokeAsync(
        string module,
        Term forms,
        Term options,
        CancellationToken cancellation
    )
    {
        Term? transformed = null;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure = null;
        var process = runtime.Spawn(async context =>
        {
            try
            {
                transformed = await BeamParseTransformRunner.InvokeInContextAsync(
                    runtime,
                    context,
                    module,
                    forms,
                    options
                );
            }
            catch (Exception error)
            {
                failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
            }

            return Term.A("ok");
        });
        Term reason = await process.Completion.WaitAsync(cancellation);
        if (!reason.Equals(Term.A("normal")))
        {
            throw new InvalidOperationException(BeamSourcePassDiagnostics.WorkerExit(reason));
        }

        failure?.Throw();

        return transformed ?? throw new InvalidOperationException(CodeGenerationDiagnostics.ParseTransformDidNotReturn(module));
    }

    private void RegisterModule(ModuleDefinition module)
    {
        foreach (var (function, arity) in module.Exports)
        {
            if (runtime.Modules.HasExport(module.Name, function, arity))
            {
                continue;
            }

            // Compiler-pass terms are build inputs and results. Register them
            // through the ordinary host binding used for build-time services.
            runtime.Modules.RegisterSource(
                module.Name,
                function,
                arity,
                (context, arguments) => Execution.InvokeAsync(
                    module,
                    function,
                    context,
                    arguments,
                    null
                ),
                module
            );
        }

        runtime.Modules.PublishModule(module.Name);
    }

    private void RegisterHostServices()
    {
        ModuleRegistry modules = runtime.Modules;
        // The managed build host has no emulator startup arguments.
        modules.Register(
            "init",
            "get_arguments",
            0,
            (_, _) => ValueTask.FromResult<Term>(Nil.Value)
        );
        modules.Register(
            "os",
            "getenv",
            1,
            (_, _) => ValueTask.FromResult<Term>(Term.A("false"))
        );
        modules.Register(
            "file",
            "get_cwd",
            0,
            (_, _) =>
            ValueTask.FromResult<Term>(Term.Tuple(Term.A("error"), Term.A("enotsup")))
        );
        modules.Register(
            "code",
            "ensure_loaded",
            1,
            (_, arguments) =>
        {
            var module = (Atom)arguments[0];

            return ValueTask.FromResult<Term>(modules.IsModuleLoaded(module.Name)
                ? Term.Tuple(Term.A("module"), module)
                : Term.Tuple(Term.A("error"), Term.A("nofile")));
        }
        );

        modules.Register(
            "io",
            "fwrite",
            2,
            (_, arguments) =>
        {
            Console.Error.WriteLine($"{arguments[0]} {arguments[1]}");

            return ValueTask.FromResult<Term>(Term.A("ok"));
        }
        );
    }

    public ValueTask DisposeAsync() => runtime.DisposeAsync();
}
