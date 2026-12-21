using System.Threading.Channels;
using System.Collections.Concurrent;
using Erlang.Compiler.Passes;

namespace Erlang.Compiler;

internal sealed class BeamTransformCodePath : IAsyncDisposable
{
    private const string ErrorTag = "error";
    private const string ModuleTag = "module";
    private const string DeadlockReason = "deadlock";
    private const string MissingFileReason = "nofile";
    private const string OnLoadFailureReason = "on_load_failure";
    private const string NotPurgedReason = "not_purged";
    private const string BadFileReason = "badfile";

    private readonly string[] directories;
    private readonly CancellationToken cancellation;
    private const string ErrorHandler = "error_handler";
    private const string UndefinedFunction = "undefined_function";
    private const string MissingExportHandler = "$handle_undefined_function";
    private const string Compiler = "compile";
    private const string NoEnvForms = "noenv_forms";
    private readonly bool managedCompiler;
    private const string Code = "code";
    private const string LoadBinary = "load_binary";
    private const string LoadFile = "load_file";
    private const string Ensure = "ensure_loaded";
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, PreparedBeamImage> current = new(StringComparer.Ordinal);
    private ProcessRuntime? runtime;
    private ProcessHandle? worker;
    private readonly Channel<Request> requests = Channel.CreateUnbounded<Request>(
        new UnboundedChannelOptions { SingleReader = true });

    private sealed record Request(PreparedBeamImage Provider, Term Forms, Term Options)
    {
        internal TaskCompletionSource<Term> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    internal BeamTransformCodePath(
        IReadOnlyList<string> codePath,
        CancellationToken cancellation,
        bool managedCompiler = false
    )
    {
        directories = codePath.Select(Path.GetFullPath).ToArray();
        this.cancellation = cancellation;
        this.managedCompiler = managedCompiler;
    }

    internal Task<Term>? Invoke(string module, Term forms, Term options)
    {
        cancellation.ThrowIfCancellationRequested();
        string? file = Find(module);
        if (file is null && !current.ContainsKey(module))
        {
            return null;
        }

        if (runtime is null)
        {
            runtime = new ProcessRuntime { CollectOnHeapPressure = true };
            if (managedCompiler)
            {
                runtime.Modules.Register(
                    Compiler,
                    NoEnvForms,
                    2,
                    CompileForms
                );
            }

            RuntimeBootstrapEtsLibrary.Register(runtime, runtime.Modules);
            new ManagedStdlibRegistration456().Register(runtime.Modules, RuntimeManagedLibraryStage456.Ets);
            runtime.Modules.Register(
                Code,
                Ensure,
                1,
                (context, args) => CodeLoad(context, Ensure, args)
            );
            runtime.Modules.Register(
                Code,
                LoadFile,
                1,
                (context, args) => CodeLoad(context, LoadFile, args)
            );
            runtime.Modules.Register(
                Code,
                LoadBinary,
                3,
                (context, args) => CodeLoad(context, LoadBinary, args)
            );
            runtime.Modules.Register(
                ErrorHandler,
                UndefinedFunction,
                3,
                ResolveCall
            );
        }

        return InvokeProvider(
            module,
            file!,
            forms,
            options
        );
    }

    private async ValueTask<Term> CompileForms(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        // A transform can enter the compiler again while the outer driver waits.
        // Keep the nested driver and all of its linked workers in a fresh session.
        return await BeamPassCompiler.OnWorkerAsync(() =>
        {
            context.Cancellation.ThrowIfCancellationRequested();
            try
            {
                object forms = PassPrimitives.ToValue(arguments[0]);
                object options = PassPrimitives.ToValue(arguments[1]);

                return PassPrimitives.ToTerm(Pass_compile.Run_noenv_forms_2(forms, options));
            }
            catch (PassPrimitives.Fault fault)
            {
                throw new ErlangException(PassPrimitives.ToTerm(fault.Reason), fault.Kind);
            }
        }).ConfigureAwait(false);
    }

    private async Task<Term> InvokeProvider(
        string module,
        string file,
        Term forms,
        Term options
    )
    {
        var provider = await EnsureLoaded(module, file).ConfigureAwait(false);
        if (provider is null || !runtime!.Modules.HasExport(module, CompilerOptionNames.ParseTransform, 2))
        {
            throw PassDiagnostics.UnsupportedTransform(module);
        }

        try
        {
            // compile:foldl_transform/3 calls each provider in the same
            // compiler process. Keep its mailbox and process dictionary.
            worker ??= runtime.Spawn(RunTransforms);
            var request = new Request(provider, forms, options);
            await requests.Writer.WriteAsync(request, cancellation).ConfigureAwait(false);
            var reply = request.Result.Task;
            var completed = await Task.WhenAny(reply, worker.Completion).WaitAsync(cancellation).ConfigureAwait(false);
            if (completed != reply)
            {
                throw new ErlangException(await worker.Completion.ConfigureAwait(false), ErlangExceptionClasses.Exit);
            }

            return await reply.ConfigureAwait(false);
        }
        catch (ErlangException exception)
        {
            throw new NotSupportedException(
                PassDiagnostics.TransformFailed(provider.Name + " " + exception.Message),
                exception);
        }
    }

    private async ValueTask<Term> RunTransforms(ProcessContext context)
    {
        await foreach (var request in requests.Reader.ReadAllAsync(cancellation))
        {
            try
            {
                Term result = await BeamParseTransformRunner.InvokeInContextAsync(
                    runtime!,
                    context,
                    request.Provider.Name,
                    request.Forms,
                    request.Options
                );
                request.Result.TrySetResult(result);
            }
            catch (Exception error) when (error is not IOwnedControlTransfer and not OperationCanceledException)
            {
                request.Result.TrySetException(error);
                _ = request.Result.Task.Exception;
            }
        }

        return Nil.Value;
    }

    private string? Find(string module)
    {
        if (module.Length == 0 || module.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || module.Contains('/') || module.Contains('\\') || module is "." or "..")
        {
            throw PassDiagnostics.UnsupportedTransform(module);
        }

        foreach (string directory in directories)
        {
            string path = Path.Combine(directory, module + ".beam");
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    // error_handler:undefined_function/3 loads only when a call is made.
    // In particular, an unused import must never run its on_load callback.
    private async ValueTask<Term> ResolveCall(ProcessContext context, IReadOnlyList<Term> request)
    {
        string module = ((Atom)request[0]).Name;
        string function = ((Atom)request[1]).Name;
        Term[] arguments = Cons.Items(request[2]).ToArray();
        var registry = runtime!.Modules;
        if (!registry.IsModuleLoaded(module) && !registry.IsOnLoadCaller(module, context.Self) && Find(module) is string path)
        {
            await EnsureLoaded(module, path).ConfigureAwait(false);
        }

        if (registry.HasExport(module, function, arguments.Length))
        {
            return await registry.Call(
                context,
                module,
                function,
                arguments
            );
        }

        if (registry.HasExport(module, MissingExportHandler, 2))
        {
            return await registry.Call(
                context,
                module,
                MissingExportHandler,
                request[1],
                request[2]
            );
        }

        throw new ErlangException(ErlangErrorReasons.UndefinedFunction);
    }

    private async Task<PreparedBeamImage?> EnsureLoaded(string module, string file)
    {
        cancellation.ThrowIfCancellationRequested();

        var gate = gates.GetOrAdd(module, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            if (current.TryGetValue(module, out var loaded))
            {
                return loaded;
            }

            byte[] bytes = await File.ReadAllBytesAsync(file, cancellation).ConfigureAwait(false);

            return await Load(module, bytes).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async ValueTask<Term> CodeLoad(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        static Term Error(string reason) => Term.Tuple(Term.A(ErrorTag), Term.A(reason));

        if (args[0] is not Atom name || operation == LoadBinary &&
            (args[1] is not (Atom or Cons or Nil) || args[2] is not BitString { IsBinary: true }))
        {
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        }

        var registry = runtime!.Modules;
        string module = name.Name;
        Term success = Term.Tuple(Term.A(ModuleTag), name);
        if (operation == Ensure && registry.IsModuleLoaded(module))
        {
            return success;
        }

        if (registry.IsOnLoadCaller(module, context.Self))
        {
            return Error(DeadlockReason);
        }

        string? path = operation == LoadBinary ? null : Find(module);
        if (path is null && operation != LoadBinary)
        {
            return Error(MissingFileReason);
        }

        var gate = gates.GetOrAdd(module, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            if (operation == Ensure && registry.IsModuleLoaded(module))
            {
                return success;
            }

            byte[] bytes = path is null
                ? ((BitString)args[2]).ToArray()
                : await File.ReadAllBytesAsync(path, cancellation).ConfigureAwait(false);
            try
            {
                var image = await Load(
                    module,
                    bytes,
                    context,
                    operation == LoadBinary
                ).ConfigureAwait(false);

                return image is null ? Error(OnLoadFailureReason) : success;
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A(NotPurgedReason)))
            {
                return Error(NotPurgedReason);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or BadImageFormatException or CompileException)
            {
                return Error(BadFileReason);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<PreparedBeamImage?> Load(
        string module,
        byte[] bytes,
        ProcessContext? context = null,
        bool purge = false
    )
    {
        BeamStructure structure = BeamLinkedCodeReader.ReadUnbound(bytes).Structure;
        if (structure.Atoms[1] != module)
        {
            throw PassDiagnostics.UnsupportedTransform(module);
        }

        var dependencies = new HashSet<string>(StringComparer.Ordinal) { module };
        foreach (BeamImport import in structure.Imports)
        {
            dependencies.Add(structure.Atoms[import.ModuleAtomIndex]!);
        }

        var registry = runtime!.Modules;
        var image = registry.PrepareBeam(bytes, new BeamDependencySelection(dependencies));
        try
        {
            if (context is not null && registry.HasOldCode(module))
            {
                if (!purge)
                {
                    throw new ErlangException(NotPurgedReason);
                }

                await runtime.PurgeModule(context, module);
            }

            if (image.HasOnLoad)
            {
                // Publish only after the callback process has terminated with reason ok.
                var result = await registry.LoadPreparedOnLoadAsync(runtime, image).ConfigureAwait(false);
                if (!result.Published)
                {
                    return null;
                }
            }
            else if (registry.PublishPreparedBeam(image).Status != BeamPublicationStatus.Published)
            {
                throw PassDiagnostics.UnsupportedTransform(module);
            }

            current[module] = image;

            return image;
        }
        finally
        {
            if (!image.IsConsumed)
            {
                image.Dispose();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        requests.Writer.TryComplete();
        if (runtime is not null)
        {
            await runtime.DisposeAsync().ConfigureAwait(false);
        }
    }
}
