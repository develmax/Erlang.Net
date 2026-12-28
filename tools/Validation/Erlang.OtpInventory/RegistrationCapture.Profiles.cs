using Erlang;
using static InventoryModel;

internal sealed partial class RegistrationCapture
{
    public List<StartupProfile> Profiles { get; } = [];

    private static Dictionary<string, RuntimeModuleSelection> NamedChoices(string profile)
    {
        bool archive = profile is SelectionNames.Archive or SelectionNames.Service or SelectionNames.SafeKernel or SelectionNames.Language;
        bool service = profile is SelectionNames.Service or SelectionNames.SafeKernel;
        // Only explicit startup profiles admit the scan and format providers.
        // An archive profile also supplies the file server and loader dependencies.
        RuntimeModuleSelection[] choices =
        [
            archive ? RuntimeModuleSelection.ManagedIoLibText() : RuntimeModuleSelection.ManagedIoLibScan(),
            archive ? RuntimeModuleSelection.ManagedIoLibFormatText() : RuntimeModuleSelection.ManagedIoLibFormatScan(),
            archive ? RuntimeModuleSelection.ManagedArchiveIoRequests() : RuntimeModuleSelection.ManagedFileIoRequests(),
            archive ? RuntimeModuleSelection.ManagedCodeLoaderInit() : RuntimeModuleSelection.ManagedInitArguments(),
            RuntimeModuleSelection.ManagedLocalLogger(),
            // The file server issues gen_server:call/3 through gen:call/4.
            RuntimeModuleSelection.Managed(SelectionNames.GenServer, [SelectionNames.Erlang, SelectionNames.Gen]),
            RuntimeModuleSelection.Managed(SelectionNames.Gen, [SelectionNames.Erlang]),
            RuntimeModuleSelection.Managed(SelectionNames.ErrorLogger, SelectionNames.ErrorDependencies),
            RuntimeModuleSelection.Managed(SelectionNames.PrimFile, SelectionNames.PrimDependencies),
            RuntimeModuleSelection.Managed(SelectionNames.File, SelectionNames.FileDependencies)
        ];
        var original = choices.ToDictionary(item => item.Module, StringComparer.Ordinal);
        if (archive)
        {
            var loader = RuntimeModuleSelection.ManagedLocalArchiveLoader();
            original.Add(loader.Module, loader);
            var server = service ? RuntimeModuleSelection.ManagedDiskLogServer() : RuntimeModuleSelection.ManagedDiskLogLookup();
            var log = service ? RuntimeModuleSelection.ManagedDiskLog() : RuntimeModuleSelection.ManagedDiskLogReader();
            original.Add(server.Module, server);
            original.Add(log.Module, log);
        }

        if (profile == SelectionNames.SafeKernel)
        {
            var application = RuntimeModuleSelection.ManagedApplicationEnvironment();
            var kernel = RuntimeModuleSelection.ManagedKernelSafe();
            original.Add(application.Module, application);
            original.Add(kernel.Module, kernel);
        }

        if (profile == SelectionNames.Language)
        {
            var writer = RuntimeModuleSelection.ManagedIoLibWriter();
            var format = RuntimeModuleSelection.ManagedIoLibFormatWriter();
            var features = RuntimeModuleSelection.ManagedErlFeatures();
            var scanner = RuntimeModuleSelection.ManagedErlScanMetadata();
            var preprocessor = RuntimeModuleSelection.ManagedEppSource();
            original[writer.Module] = writer;
            original[format.Module] = format;
            original.Add(features.Module, features);
            original.Add(scanner.Module, scanner);
            original.Add(preprocessor.Module, preprocessor);
        }

        return original;
    }

    internal static StartupProfile.Choice Observe(
        ProcessRuntime runtime,
        RuntimeLibraryModuleSnapshot snapshot,
        IEnumerable<string> requested
    )
    {
        if (snapshot.Backend != RuntimeModuleBackend.Managed || snapshot.RegistryImports.Count != 0 || snapshot.InputSha256 is not null
            || snapshot.Dependencies.Any(entry => entry.Backend != RuntimeModuleBackend.Managed))
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);

        string name = snapshot.Module;
        string[] exports = Sorted(snapshot.Exports.Select(e => Key(name, e.Name, e.Arity)));
        if (!Registrations(runtime.Modules, name).SetEquals(exports))
            throw new InvalidDataException(InventoryDiagnostics.StartupExports);

        string[] dependencies = Sorted(snapshot.Dependencies.Select(d => d.Module));
        if (!dependencies.SequenceEqual(Sorted(requested), StringComparer.Ordinal))
            throw new InvalidDataException(InventoryDiagnostics.Component(name));
        string[] assemblies = Sorted(snapshot.ManagedAssemblies.Select(x => x.AssemblyName.Split(',')[0]));
        var native = Sorted(snapshot.NativePrimitives.Select(e => Key(name, e.Name, e.Arity)));

        return new StartupProfile.Choice(
            name,
            dependencies,
            exports,
            assemblies,
            native
        );
    }

    private async Task<HashSet<string>> Measure(
        string profile,
        IReadOnlyDictionary<string, RuntimeModuleSelection> admitted,
        Dictionary<string, RuntimeModuleSelection> replacements,
        bool fileServer
    )
    {
        var candidates = admitted.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
        foreach (var (name, request) in replacements)
            candidates[name] = request;

        // A local logger does not implement the general logger surface.
        // Measure the ordinary provider and all of its clients separately.
        // Build each specialized request from its actual transitive dependencies.
        if (fileServer)
        {
            var pending = new Stack<string>(replacements.Keys);
            pending.Push(SelectionNames.FileServer);
            pending.Push(SelectionNames.Filters);
            if (profile is SelectionNames.Archive or SelectionNames.Service or SelectionNames.SafeKernel or SelectionNames.Language)
                foreach (string name in SelectionNames.NeedsArchive)
                    pending.Push(name);

            var requested = new HashSet<string>(StringComparer.Ordinal);
            while (pending.TryPop(out string? name))
            {
                if (!requested.Add(name))
                    continue;
                if (!candidates.TryGetValue(name, out var choice))
                    throw new InvalidDataException(InventoryDiagnostics.Component(name));
                foreach (string dependency in choice.Dependencies)
                    pending.Push(dependency);
            }

            candidates = requested.ToDictionary(name => name, name => candidates[name], StringComparer.Ordinal);
        }

        var closure = candidates.Keys.ToHashSet(StringComparer.Ordinal);
        while (closure.RemoveWhere(name => !candidates[name].Dependencies.All(closure.Contains)) != 0)
        {
        }
        if (fileServer && !closure.SetEquals(candidates.Keys))
            throw new InvalidDataException(InventoryDiagnostics.IncompleteSelection(profile, candidates.Keys.Except(closure)));

        var selection = new RuntimeLibrarySelection(closure.Select(name => candidates[name]));
        var options = new RuntimeLibraryStartupOptions { StartLocalFileServer = fileServer };
        var observed = new List<StartupProfile.Choice>();
        await using (var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None))
        {
            foreach (var snapshot in runtime.LibrarySelection.Modules)
            {
                string name = snapshot.Module;
                var choice = Observe(runtime, snapshot, candidates[name].Dependencies);
                observed.Add(choice);
                var (_, dependencies, exports, assemblies, native) = choice;
                Managed.UnionWith(exports);
                Native.UnionWith(native);
                if (Assemblies.TryGetValue(name, out string[]? prior))
                    Assemblies[name] = Sorted(prior.Union(assemblies, StringComparer.Ordinal));
                else
                {
                    // StartupRequires describes the first measured selection for this module.
                    // Keep the actual requests for every other profile in the machine report.
                    Requires[name] = dependencies;
                    Assemblies.Add(name, assemblies);
                }
            }
        }

        StrictStartup strict = await StrictStartup.Check(selection, fileServer, observed);
        if (!closure.SetEquals(observed.Select(x => x.Module)) || strict.Available && !closure.SetEquals(strict.Modules))
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);
        if (Profiles.Count > 0 && Strict.Available != strict.Available)
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);

        Strict = new(strict.Available, Sorted(Strict.Modules.Union(strict.Modules, StringComparer.Ordinal)));
        Profiles.Add(new StartupProfile(
            profile,
            fileServer,
            observed.OrderBy(row => row.Module, StringComparer.Ordinal).ToArray(),
            candidates.Keys.Except(closure).Order(StringComparer.Ordinal)
                .ToDictionary(name => name, name => Sorted(candidates[name].Dependencies.Except(closure)), StringComparer.Ordinal),
            strict
        ));

        return closure;
    }
}
