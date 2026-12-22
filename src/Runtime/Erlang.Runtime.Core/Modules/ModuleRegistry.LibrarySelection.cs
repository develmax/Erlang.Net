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
        var bindings802 = CaptureStartupPreparation802(request, bootstrap);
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
                        foreach (var signature in bindings802.Keys.Where(key => key.Module == choice.Module))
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
                bindings802
            );
            lock (gate)
            {
                ValidateStartupPreparation802(result);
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
        bool self = caller.Module == module;
        bool declared = self || caller.Dependencies.Contains(module, StringComparer.Ordinal);
        bool chosen = plan.Request.Modules.Any(choice => choice.Module == module);
        if (caller.RegistryImports && !chosen && !declared)
            return;
        bool exists = selectedBeam
            ? target!.Code.Exports.Any(export => export.Name == function && export.Arity == import.Arity)
            : functions.ContainsKey((module, function, import.Arity));
        if (!declared || !chosen || !exists)
            throw new InvalidOperationException(LibrarySelectionNames.Dependency + LibrarySelectionNames.ContextSeparator + caller.Module
                + LibrarySelectionNames.DependencyArrow + module + LibrarySelectionNames.FunctionSeparator + function
                + LibrarySelectionNames.AritySeparator + import.Arity);
    }

    internal void PublishStartupLibraries(RuntimeLibraryPreparedSelection plan)
    {
        using var source = EnterSourceMutation();
        using var modification = CodeModification.Enter();
        lock (gate)
        {
            ValidateStartupPreparation802(plan);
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
                ModuleCodeImage expected = beam ? prepared!.ExecutionIdentity.Image : plan.BootstrapImages[choice.Module];
                var exports = functions.Where(pair => pair.Key.Module == choice.Module).ToArray();
                if (oldCode.ContainsKey(choice.Module) || !ReferenceEquals(codeImages.GetValueOrDefault(choice.Module), expected)
                    || exports.Length == 0 || exports.Any(pair => beam
                        ? !ReferenceEquals(sourceOwners.GetValueOrDefault(pair.Key), prepared)
                        : sourceOwners.ContainsKey(pair.Key)))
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
