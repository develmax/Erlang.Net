using System.Security.Cryptography;

namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal RuntimeLibraryPreparedSelection PrepareStartupLibraries(RuntimeLibrarySelection request)
        => PrepareStartupLibrariesCore(request, null);

    internal RuntimeLibraryPreparedSelection PrepareStartupLibrariesWithOnLoad(
        RuntimeLibrarySelection request,
        IReadOnlyList<string> onLoadOrder
    ) => PrepareStartupLibrariesCore(request, onLoadOrder);

    private RuntimeLibraryPreparedSelection PrepareStartupLibrariesCore(
        RuntimeLibrarySelection request,
        IReadOnlyList<string>? onLoadOrder
    )
    {
        var images = new Dictionary<string, PreparedBeamImage>(StringComparer.Ordinal);
        var bootstrap = new Dictionary<string, ModuleCodeImage>(StringComparer.Ordinal);
        var libraryBindings = CaptureStartupPreparation802(request, bootstrap);
        try
        {
            foreach (RuntimeModuleSelection choice in request.Modules)
            {
                ModuleCodeImage? image = bootstrap.GetValueOrDefault(choice.Module);
                if (choice.Backend != RuntimeModuleBackend.Beam)
                    continue;
                PreparedBeamImage? prepared = null;
                try
                {
                    prepared = choice.RegistryImports
                        ? PrepareBeamWithRegistryImports(choice.OwnedImage)
                        : PrepareBeam(choice.OwnedImage, new BeamDependencySelection(choice.Dependencies.Append(choice.Module)));
                    if (prepared.Name != choice.Module || prepared.HasOnLoad && onLoadOrder is null)
                        throw new InvalidDataException(LibrarySelectionNames.Request);
                    if (choice.Module == InitializationNames.Module && image is not null
                        && !prepared.Code.Exports.Any(export => export.Name == InitializationNames.Boot && export.Arity == 1))
                        throw new InvalidDataException(LibrarySelectionNames.MissingExport);
                    lock (gate)
                    {
                        foreach (var signature in libraryBindings.Keys.Where(key => key.Module == choice.Module))
                            if (!prepared.Code.Exports.Any(export => export.Name == signature.Function && export.Arity == signature.Arity))
                                throw new InvalidDataException(LibrarySelectionNames.MissingExport + LibrarySelectionNames.ContextSeparator
                                    + choice.Module + LibrarySelectionNames.FunctionSeparator + signature.Function
                                    + LibrarySelectionNames.AritySeparator + signature.Arity);
                        if (image is not null)
                            RequireStartupNativeBootstrap(
                                choice.Module,
                                prepared,
                                LibrarySelectionNames.ManagedModules.Contains(choice.Module, StringComparer.Ordinal)
                            );
                    }
                    images.Add(choice.Module, prepared);
                }
                catch (Exception error)
                {
                    prepared?.Dispose();
                    throw new InvalidOperationException(LibrarySelectionNames.Phase + LibrarySelectionNames.ContextSeparator + choice.Module, error);
                }
            }
            string[] callbacks = images.Values.Where(image => image.HasOnLoad).Select(image => image.Name).ToArray();
            if (onLoadOrder is not null && (callbacks.Length != onLoadOrder.Count
                || !callbacks.ToHashSet(StringComparer.Ordinal).SetEquals(onLoadOrder)))
                throw new InvalidOperationException(LibrarySelectionNames.OnLoadOrder);
            var result = new RuntimeLibraryPreparedSelection(
                request,
                images,
                bootstrap,
                onLoadOrder ?? Array.Empty<string>(),
                libraryBindings
            );
            lock (gate)
            {
                ValidateStartupPreparation802(result);
                foreach (RuntimeModuleSelection choice in request.Modules.Where(value => value.Backend == RuntimeModuleBackend.Managed))
                    foreach (var import in DirectOtpModuleNames.Imports(choice.Module))
                        ValidateSelectedImport(
                            result,
                            choice,
                            import.Module,
                            import.Function,
                            import.Arity
                        );
                foreach (RuntimeModuleSelection choice in request.Modules.Where(value => value.Backend == RuntimeModuleBackend.Beam))
                    foreach (BeamImport import in images[choice.Module].Code.Structure.Imports)
                        ValidateStartupImport(
                            result,
                            choice,
                            images[choice.Module].Code,
                            import
                        );
            }

            return result;
        }
        catch
        {
            foreach (PreparedBeamImage image in images.Values) image.Dispose();
            throw;
        }
    }

    private void ValidateStartupImport(
        RuntimeLibraryPreparedSelection plan,
        RuntimeModuleSelection caller,
        BeamLinkedCode code,
        BeamImport import
    )
    {
        string module = code.Structure.Atoms[import.ModuleAtomIndex]!;
        string function = code.Structure.Atoms[import.FunctionAtomIndex]!;
        if (module == ErlangModuleNames.Module && function == BeamPreparationNames.GetModuleInfo && import.Arity is 1 or 2)
            return;
        bool selectedBeam = plan.Images.TryGetValue(module, out PreparedBeamImage? target);
        bool native = selectedBeam
            ? target!.ExecutionIdentity.NativePrimitives.ContainsKey((function, import.Arity))
            : IsNativeEntry(module, function, import.Arity);
        if (native || IsRuntimeIntrinsic(module, function, import.Arity))
            return;
        ValidateSelectedImport(
            plan,
            caller,
            module,
            function,
            import.Arity
        );
    }

    private void ValidateSelectedImport(
        RuntimeLibraryPreparedSelection plan,
        RuntimeModuleSelection caller,
        string module,
        string function,
        int arity
    )
    {
        bool selectedBeam = plan.Images.TryGetValue(module, out PreparedBeamImage? target);
        bool self = caller.Module == module;
        bool declared = self || caller.Dependencies.Contains(module, StringComparer.Ordinal);
        var selection = plan.Request.Modules.FirstOrDefault(choice => choice.Module == module);
        bool chosen = selection is not null;
        if (caller.RegistryImports && !chosen && !declared)
            return;
        bool exists = selectedBeam
            ? target!.Code.Exports.Any(export => export.Name == function && export.Arity == arity)
            : selection?.ClrExports?.Contains((function, arity)) ?? functions.ContainsKey((module, function, arity));
        if (!declared || !chosen || !exists)
            throw new InvalidOperationException(LibrarySelectionNames.Dependency + LibrarySelectionNames.ContextSeparator + caller.Module
                + LibrarySelectionNames.DependencyArrow + module + LibrarySelectionNames.FunctionSeparator + function
                + LibrarySelectionNames.AritySeparator + arity);
    }

    internal void PublishStartupLibraries(RuntimeLibraryPreparedSelection plan)
    {
        using var source = EnterSourceMutation();
        using var modification = CodeModification.Enter();
        lock (gate)
        {
            ValidateStartupPreparation802(plan);
            foreach (var choice in plan.Request.Modules.Where(c => c.Backend == RuntimeModuleBackend.Clr))
            {
                string module = choice.Module;
                var primitives = new Dictionary<(string, int), ErlangFunction>();
                foreach (var (function, arity) in choice.ClrExports!)
                {
                    if (!IsNativeEntry(module, function, arity))
                        continue;
                    var key = (module, function, arity);
                    primitives.Add((function, arity), functions[key]);
                }
                if (loadedModules.ContainsKey(module))
                    DeleteModule(module);
                choice.PublishClr!(this, primitives);
                codeImages[module].ClrPrimitives = primitives;
                plan.ClrImages.Add(module, codeImages[module]);
            }
            PreparedBeamImage[] ordinary = plan.Images.Values.Where(image => !image.HasOnLoad)
                .OrderBy(image => image.Name, StringComparer.Ordinal).ToArray();
            if (ordinary.Length == 0)
                return;
            BeamPublicationResult result = PublishPreparedBeam(ordinary);
            if (result.Status != BeamPublicationStatus.Published)
                throw new InvalidOperationException(LibrarySelectionNames.Publish + LibrarySelectionNames.ContextSeparator + result.Status);
        }
    }

    internal RuntimeLibrarySelectionSnapshot CaptureStartupLibraries(RuntimeLibraryPreparedSelection plan)
    {
        lock (gate)
        {
            var modules = new List<RuntimeLibraryModuleSnapshot>();
            foreach (RuntimeModuleSelection choice in plan.Request.Modules)
            {
                bool beam = plan.Images.TryGetValue(choice.Module, out PreparedBeamImage? prepared);
                ModuleCodeImage expected = beam ? prepared!.ExecutionIdentity.Image : plan.ClrImages.GetValueOrDefault(choice.Module) ?? plan.BootstrapImages[choice.Module];
                var exports = functions.Where(pair => pair.Key.Module == choice.Module).ToArray();
                if (oldCode.ContainsKey(choice.Module) || !ReferenceEquals(codeImages.GetValueOrDefault(choice.Module), expected)
                    || exports.Length == 0 || exports.Any(pair => beam
                        ? !ReferenceEquals(sourceOwners.GetValueOrDefault(pair.Key), prepared)
                        : !ReferenceEquals(sourceOwners.GetValueOrDefault(pair.Key), choice.ClrOwner)))
                    throw new InvalidOperationException(LibrarySelectionNames.Owner + LibrarySelectionNames.ContextSeparator + choice.Module);
                var primitiveBodies = beam ? prepared!.ExecutionIdentity.NativePrimitives.Values : Array.Empty<ErlangFunction>();
                var assemblies = (beam ? primitiveBodies : exports.Select(pair => pair.Value))
                    .Select(body => new RuntimeLibraryAssemblyIdentity(
                        body.Method.Module.Assembly.GetName().FullName ?? body.Method.Module.Assembly.GetName().Name!,
                        body.Method.Module.ModuleVersionId
                    ));
                IEnumerable<string> dependencies = choice.Dependencies;
                IReadOnlyList<string> registryImports = Array.Empty<string>();
                if (choice.RegistryImports)
                {
                    var imported = prepared!.RegistryModuleDependencies;
                    dependencies = dependencies.Where(imported.Contains);
                    registryImports = Array.AsReadOnly(imported.Except(plan.Request.Modules.Select(m => m.Module))
                        .Order(StringComparer.Ordinal).ToArray());
                }

                modules.Add(new(
                    choice.Module,
                    choice.Backend,
                    expected,
                    beam ? Convert.ToHexString(SHA256.HashData(choice.OwnedImage.Span)) : null,
                    (BitString)ModuleInformation(choice.Module, ModuleInformationKeys.Md5),
                    exports.Select(pair => new BeamFunctionSignature(pair.Key.Function, pair.Key.Arity)),
                    exports.Where(pair => IsNativeEntry(pair.Key.Module, pair.Key.Function, pair.Key.Arity)).Select(pair => new BeamFunctionSignature(pair.Key.Function, pair.Key.Arity)),
                    assemblies,
                    dependencies.Select(module => new RuntimeLibraryDependencySnapshot(module, plan.Request.Modules.Single(value => value.Module == module).Backend))
                )
                { RegistryImports = registryImports });
            }

            return new(modules);
        }
    }
}
