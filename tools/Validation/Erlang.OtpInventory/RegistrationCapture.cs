using Erlang;
using Erlang.Otp;

internal sealed class RegistrationCapture
{
    public StrictStartup Strict { get; private set; } = new(false, []);
    public HashSet<string> Runtime { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Readiness { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Catalog { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Managed { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Host { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Native { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string[]> Requires { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string[]> Assemblies { get; } = new(StringComparer.Ordinal);

    public static async Task<RegistrationCapture> Capture(string[] names)
    {
        var result = new RegistrationCapture();
        await using (var runtime = new ProcessRuntime())
        {
            result.Runtime.UnionWith(Registrations(runtime.Modules));
            await runtime.InitializeModulesAsync(OtpModules.Register);
            result.Readiness.UnionWith(Registrations(runtime.Modules));
        }

        await using (var runtime = new ProcessRuntime())
        {
            await runtime.InitializeModulesAsync(registry => RuntimeNativePrimitiveProviders.RegisterCatalog(runtime, registry));
            result.Catalog.UnionWith(Registrations(runtime.Modules));
            result.Catalog.ExceptWith(result.Runtime);
        }

        // Explore the public admission checks without parsing or mirroring the runtime allow list.
        foreach (string name in names.Order(StringComparer.Ordinal))
        {
            if (Admits(name, names))
                result.Requires.Add(name, Required(name, names));
        }
        var closure = result.Requires.Keys.ToHashSet(StringComparer.Ordinal);
        while (closure.RemoveWhere(name => !result.Requires[name].All(closure.Contains)) != 0)
        {
        }
        var selection = new RuntimeLibrarySelection(closure.Select(name => RuntimeModuleSelection.Managed(name, result.Requires[name])));
        await using (ProcessRuntime runtime = await ProcessRuntime.CreateAsync(selection))
        {
            foreach (var snapshot in runtime.LibrarySelection.Modules)
            {
                if (snapshot.Backend != RuntimeModuleBackend.Managed || snapshot.RegistryImports.Count != 0 || snapshot.InputSha256 is not null)
                    throw new InvalidDataException(InventoryDiagnostics.StartupImage);
                string name = snapshot.Module;
                string[] exports = snapshot.Exports.Select(e => Key(name, e.Name, e.Arity)).ToArray();
                if (!Registrations(runtime.Modules, name).SetEquals(exports))
                    throw new InvalidDataException(InventoryDiagnostics.StartupExports);
                result.Managed.UnionWith(exports);
                result.Native.UnionWith(snapshot.NativePrimitives.Select(e => Key(name, e.Name, e.Arity)));
                result.Assemblies.Add(name, snapshot.ManagedAssemblies.Select(x => x.AssemblyName.Split(',')[0]).Order(StringComparer.Ordinal).ToArray());
            }
        }

        result.Strict = await StrictStartup.Check(selection);
        if (!closure.SetEquals(result.Assemblies.Keys) || result.Strict.Available && !closure.SetEquals(result.Strict.Modules))
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);

        // Some C# wrappers require selecting helpers that have no Managed startup choice.
        // Record their publicly registered exports separately, without loading original BEAM.
        foreach (string name in result.Requires.Keys.Except(closure))
        {
            await using var runtime = new ProcessRuntime();
            await runtime.InitializeModulesAsync(registry =>
            {
                switch (name)
                {
                    case CodeModule.Name:
                        CodeModule.Register(registry);
                        break;
                    case DetsModule.Name:
                        DetsModule.Register(registry);
                        break;
                    case IoLibrary.Name:
                        RuntimeBootstrapIoLibrary.Register(runtime, registry);
                        IoLibrary.Register(registry);
                        break;
                    default:
                        throw new InvalidDataException(InventoryDiagnostics.Component(name));
                }
            });
            result.Host.UnionWith(Registrations(runtime.Modules, name));
        }

        return result;
    }

    private static bool Admits(string name, IEnumerable<string> dependencies)
    {
        try
        {
            _ = RuntimeModuleSelection.Managed(name, dependencies);

            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string[] Required(string name, string[] names)
    {
        if (Admits(name, []))
            return [];

        // Managed admission checks presence of every required name and
        // accepts additional names. If removing a group succeeds, no member
        // of that group is required. Subdivide only failed exclusions.
        var required = new List<string>();

        void Exclude(int first, int count)
        {
            if (count == 0 || Admits(name, names.Where((_, index) => index < first || index >= first + count)))
                return;
            if (count == 1)
            {
                required.Add(names[first]);

                return;
            }
            int left = count / 2;
            Exclude(first, left);
            Exclude(first + left, count - left);
        }

        Exclude(0, names.Length);
        string[] dependencies = required.Order(StringComparer.Ordinal).ToArray();
        // The reduced set must itself pass the real startup constructor.
        _ = RuntimeModuleSelection.Managed(name, dependencies);

        return dependencies;
    }

    private static HashSet<string> Registrations(ModuleRegistry registry, string? only = null)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (module, name, arity) in registry.Exports)
        {
            if (only is not null && module != only)
                continue;
            if (registry.SourceOwner(module, name, arity) is not null)
                throw new InvalidDataException(InventoryDiagnostics.UnexpectedOwner);
            result.Add(Key(module, name, arity));
        }

        return result;
    }

    private static string Key(string module, string name, int arity) => $"{module}:{name}/{arity}";
}
