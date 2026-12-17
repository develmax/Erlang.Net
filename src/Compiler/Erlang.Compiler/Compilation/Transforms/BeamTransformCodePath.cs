using Erlang.Compiler.Passes;

namespace Erlang.Compiler;

internal sealed class BeamTransformCodePath : IAsyncDisposable
{
    private readonly string[] directories;
    private readonly CancellationToken cancellation;
    private readonly Dictionary<string, PreparedBeamImage> images = new(StringComparer.Ordinal);
    private ProcessRuntime? runtime;

    internal BeamTransformCodePath(IReadOnlyList<string> codePath, CancellationToken cancellation)
    {
        directories = codePath.Select(Path.GetFullPath).ToArray();
        this.cancellation = cancellation;
    }

    internal Task<Term>? Invoke(string module, Term forms, Term options)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!images.TryGetValue(module, out var provider))
        {
            string? file = Find(module);
            if (file is null)
            {
                return null;
            }

            runtime ??= new ProcessRuntime();
            LoadImports(runtime.Modules, module, file);
            provider = images[module];
        }

        if (!runtime!.Modules.HasExport(module, CompilerOptionNames.ParseTransform, 2))
        {
            throw PassDiagnostics.UnsupportedTransform(module);
        }

        return InvokeProvider(provider, forms, options);
    }

    private async Task<Term> InvokeProvider(PreparedBeamImage provider, Term forms, Term options)
    {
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

    private void LoadImports(ModuleRegistry registry, string module, string path)
    {
        var pending = new Queue<(string Name, string Path)>();
        var scheduled = new HashSet<string>(StringComparer.Ordinal) { module };
        var batch = new List<PreparedBeamImage>();
        pending.Enqueue((module, path));
        try
        {
            while (pending.TryDequeue(out var item))
            {
                cancellation.ThrowIfCancellationRequested();
                byte[] bytes = File.ReadAllBytes(item.Path);
                BeamStructure structure = BeamLinkedCodeReader.ReadUnbound(bytes).Structure;
                if (structure.Atoms[1] != item.Name || registry.IsModuleLoaded(item.Name))
                {
                    throw PassDiagnostics.UnsupportedTransform(item.Name);
                }

                var dependencies = new HashSet<string>(StringComparer.Ordinal) { item.Name };
                foreach (BeamImport import in structure.Imports)
                {
                    string dependency = structure.Atoms[import.ModuleAtomIndex]!;
                    if (!dependencies.Add(dependency) || registry.IsModuleLoaded(dependency) || !scheduled.Add(dependency))
                    {
                        continue;
                    }

                    if (Find(dependency) is string file)
                    {
                        pending.Enqueue((dependency, file));
                    }
                }

                batch.Add(registry.PrepareBeam(bytes, new BeamDependencySelection(dependencies)));
            }

            cancellation.ThrowIfCancellationRequested();
            if (registry.PublishPreparedBeam(batch.ToArray()).Status != BeamPublicationStatus.Published)
            {
                throw PassDiagnostics.UnsupportedTransform(module);
            }

            foreach (var image in batch)
            {
                images.Add(image.Name, image);
            }
        }
        finally
        {
            foreach (var image in batch)
            {
                if (!image.IsConsumed)
                {
                    image.Dispose();
                }
            }
        }
    }

    public ValueTask DisposeAsync() => runtime?.DisposeAsync() ?? ValueTask.CompletedTask;
}
