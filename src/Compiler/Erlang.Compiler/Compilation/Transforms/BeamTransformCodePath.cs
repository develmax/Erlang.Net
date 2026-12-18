using System.Collections.Concurrent;
using Erlang.Compiler.Passes;

namespace Erlang.Compiler;

internal sealed class BeamTransformCodePath : IAsyncDisposable
{
    private readonly string[] directories;
    private readonly CancellationToken cancellation;
    private const string ErrorHandler = "error_handler";
    private const string UndefinedFunction = "undefined_function";
    private const string MissingExportHandler = "$handle_undefined_function";
    private readonly ConcurrentDictionary<string, Lazy<Task<PreparedBeamImage?>>> loads = new(StringComparer.Ordinal);
    private readonly AsyncLocal<HashSet<string>?> initializing = new();
    private ProcessRuntime? runtime;

    internal BeamTransformCodePath(IReadOnlyList<string> codePath, CancellationToken cancellation)
    {
        directories = codePath.Select(Path.GetFullPath).ToArray();
        this.cancellation = cancellation;
    }

    internal Task<Term>? Invoke(string module, Term forms, Term options)
    {
        cancellation.ThrowIfCancellationRequested();
        string? file = Find(module);
        if (file is null)
        {
            return null;
        }

        if (runtime is null)
        {
            runtime = new ProcessRuntime();
            runtime.Modules.Register(
                ErrorHandler,
                UndefinedFunction,
                3,
                ResolveCall
            );
        }

        return InvokeProvider(
            module,
            file,
            forms,
            options
        );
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
            return await BeamParseTransformRunner.InvokePreparedAsync(
                runtime!,
                provider,
                forms,
                options,
                cancellation
            ).ConfigureAwait(false);
        }
        catch (ErlangException exception)
        {
            throw new NotSupportedException(
                PassDiagnostics.TransformFailed(provider.Name + " " + exception.Message),
                exception);
        }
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
        if (!registry.IsModuleLoaded(module) && Find(module) is string path)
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
        if (initializing.Value?.Contains(module) == true)
        {
            return null;
        }

        var pending = loads.GetOrAdd(module, name => new Lazy<Task<PreparedBeamImage?>>(() => Load(name, file)));
        try
        {
            var image = await pending.Value.WaitAsync(cancellation).ConfigureAwait(false);
            if (image is null)
            {
                loads.TryRemove(new(module, pending));
            }

            return image;
        }
        catch
        {
            loads.TryRemove(new(module, pending));
            throw;
        }
    }

    private async Task<PreparedBeamImage?> Load(string module, string file)
    {
        byte[] bytes = await File.ReadAllBytesAsync(file, cancellation).ConfigureAwait(false);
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
            if (image.HasOnLoad)
            {
                var previous = initializing.Value;
                initializing.Value = new HashSet<string>(previous ?? [], StringComparer.Ordinal) { module };
                try
                {
                    // code_server:finish_on_load publishes only after the
                    // callback process has terminated with reason ok.
                    var result = await registry.LoadPreparedOnLoadAsync(runtime, image).ConfigureAwait(false);

                    return result.Published ? image : null;
                }
                finally
                {
                    initializing.Value = previous;
                }
            }

            if (registry.PublishPreparedBeam(image).Status != BeamPublicationStatus.Published)
            {
                throw PassDiagnostics.UnsupportedTransform(module);
            }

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

    public ValueTask DisposeAsync() => runtime?.DisposeAsync() ?? ValueTask.CompletedTask;
}
