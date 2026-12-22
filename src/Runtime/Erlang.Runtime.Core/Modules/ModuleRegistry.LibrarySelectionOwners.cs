namespace Erlang;

public sealed partial class ModuleRegistry
{
    private ModuleCodeDescriptor? initializerDescriptor;
    private ModuleCodeImage? initializerImage;

    internal void PublishInitializer()
    {
        initializerDescriptor = ModuleCodeFingerprints.Owner(typeof(RuntimeInitializer));
        PublishModuleCode(InitializationNames.Module, initializerDescriptor);
        initializerImage = codeImages[InitializationNames.Module];
    }

    private ModuleCodeImage? RequireStartupOwner(RuntimeModuleSelection choice)
    {
        string module = choice.Module;
        var entries = functions.Where(pair => pair.Key.Module == module).ToArray();
        bool hasImage = codeImages.TryGetValue(module, out ModuleCodeImage? image);
        bool preloaded = preloadedModules.ContainsKey(module);
        bool loaded = loadedModules.ContainsKey(module);
        bool managed = LibrarySelectionNames.ManagedModules.Contains(module, StringComparer.Ordinal);
        if (oldCode.ContainsKey(module) || sourceOwners.Keys.Any(key => key.Module == module))
            throw StartupOwnerFailure(module);
        if (!hasImage && !preloaded && !loaded && entries.Length == 0)
        {
            if (choice.Backend == RuntimeModuleBackend.Managed)
                throw StartupOwnerFailure(module);

            return null;
        }
        // init owns an empty bootstrap descriptor until the first real image is published.
        if (module == InitializationNames.Module && choice.Backend != RuntimeModuleBackend.Managed
            && hasImage && loaded && entries.Length == 0 && initializerDescriptor is not null
            && ReferenceEquals(image, initializerImage)
            && ReferenceEquals(codeDescriptors.GetValueOrDefault(module), initializerDescriptor))
            return image;
        if (!hasImage || !preloaded || !loaded || entries.Length == 0)
            throw StartupOwnerFailure(module);
        foreach (var entry in entries)
        {
            var key = entry.Key;
            bool bound = runtimeErrorBindings.TryGetValue(key, out RuntimeErrorBinding? binding)
                && ReferenceEquals(binding.Body, entry.Value) && ReferenceEquals(binding.Image, image);
            if (!(bound || IsRuntimeIntrinsic(key.Module, key.Function, key.Arity))
                || !managed && !IsNativeEntry(key.Module, key.Function, key.Arity))
                throw StartupOwnerFailure(module);
        }
        if (!managed && choice.Backend == RuntimeModuleBackend.Managed)
            throw StartupOwnerFailure(module);

        return image;
    }

    private void RequireStartupNativeBootstrap(string module, PreparedBeamImage prepared, bool primitivesOnly)
    {
        foreach (var entry in functions.Where(pair => pair.Key.Module == module))
        {
            if (primitivesOnly && !IsNativeEntry(entry.Key.Module, entry.Key.Function, entry.Key.Arity))
                continue;
            if (!prepared.ExecutionIdentity.NativePrimitives.TryGetValue((entry.Key.Function, entry.Key.Arity), out ErlangFunction? body)
                || !ReferenceEquals(body, entry.Value))
                throw new InvalidDataException(LibrarySelectionNames.Primitive + LibrarySelectionNames.ContextSeparator + module
                    + LibrarySelectionNames.FunctionSeparator + entry.Key.Function + LibrarySelectionNames.AritySeparator + entry.Key.Arity);
        }
    }

    private static InvalidOperationException StartupOwnerFailure(string module)
        => new(LibrarySelectionNames.Owner + LibrarySelectionNames.ContextSeparator + module);
}
