using Erlang;
using Erlang.Otp;

internal sealed partial class RegistrationCapture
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
        var initial = result.Requires.ToDictionary(
            pair => pair.Key,
            pair => RuntimeModuleSelection.Managed(pair.Key, pair.Value),
            StringComparer.Ordinal
        );
        var closure = await result.Measure(
            SelectionNames.Ordinary,
            initial,
            new(StringComparer.Ordinal),
            fileServer: false
        );
        await result.Measure(
            SelectionNames.Scan,
            initial,
            NamedChoices(SelectionNames.Scan),
            fileServer: true
        );
        await result.Measure(
            SelectionNames.Archive,
            initial,
            NamedChoices(SelectionNames.Archive),
            fileServer: true
        );
        await result.Measure(
            SelectionNames.Service,
            initial,
            NamedChoices(SelectionNames.Service),
            fileServer: true
        );
        await result.Measure(
            SelectionNames.SafeKernel,
            initial,
            NamedChoices(SelectionNames.SafeKernel),
            fileServer: true
        );
        await result.Measure(
            SelectionNames.Language,
            initial,
            NamedChoices(SelectionNames.Language),
            fileServer: true
        );
        if (!SelectionNames.NeedsArchive.All(result.Assemblies.ContainsKey))
            throw new InvalidDataException(InventoryDiagnostics.StartupImage);

        // Retain broad component probes even when a named configuration
        // selects a smaller subset of the same public module.
        foreach (string name in initial.Keys.Except(closure))
        {
            if (name != IoLibrary.Name && result.Assemblies.ContainsKey(name))
                continue;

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
