using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class DelayBinaryOriginalAdmission
{
    internal static async Task Run()
    {
        // Separate owner/selection from the strict two-module worker consumer.
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(DelayBinaryOriginalNames.Runtime)
        ]);
        await using ProcessRuntime runtime = await ProcessRuntime.CreateAsync(selection, CancellationToken.None);
        byte[] bytes = DelayBinaryOriginalAccess.Resource(DelayBinaryOriginalNames.DistUtilImage);
        string[] imports = JsonSerializer.Deserialize<string[]>(DelayBinaryOriginalAccess.Resource(DelayBinaryOriginalNames.DistUtilImports))!;
        BeamFunctionSignature[] expected = JsonSerializer.Deserialize<BeamFunctionSignature[]>(DelayBinaryOriginalAccess.Resource(DelayBinaryOriginalNames.DistUtilExports))!;
        PreparedBeamImage image = runtime.Modules.PrepareBeam(bytes, new BeamDependencySelection(imports));
        DelayBinaryOriginalAccess.Require(image.Name == DelayBinaryOriginalNames.DistUtilModule
            && image.NativePrimitiveExports.Count == 0 && image.RegistryModuleDependencies.SetEquals(imports)
            && !runtime.Modules.IsModuleLoaded(image.Name));
        DelayBinaryOriginalAccess.Require(runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
        var exports = runtime.Modules.Exports.Where(value => value.Module == image.Name).ToArray();
        bool owners = exports.All(value => ReferenceEquals(runtime.Modules.SourceOwner(value.Module, value.Function, value.Arity), image));
        bool exactExports = exports.Select(value => (value.Function, value.Arity)).ToHashSet()
            .SetEquals(expected.Select(value => (value.Name, value.Arity)));
        DelayBinaryOriginalAccess.Require(image.IsConsumed && owners && exports.Length > 0 && exactExports
            && runtime.NativePrimitives.Selection == RuntimeNativePrimitives.None && runtime.NativePrimitives.Bindings.Count == 0
            && runtime.LibrarySelection.Modules.Count == 1 && runtime.LibrarySelection.Modules.All(module =>
                module.Module == DelayBinaryOriginalNames.Runtime && module.Backend == RuntimeModuleBackend.Managed));
        string output = Path.Combine(DelayBinaryOriginalNames.ArtifactRoot, Guid.NewGuid().ToString(DelayBinaryOriginalNames.GuidFormat));
        Directory.CreateDirectory(output);
        File.WriteAllText(
            Path.Combine(output, DelayBinaryOriginalNames.AdmissionReceipt),
            JsonSerializer.Serialize(new
            {
                OriginalImageSha256 = Convert.ToHexString(SHA256.HashData(bytes)),
                NativeMd5 = Convert.ToHexString(image.NativeMd5.ToArray()),
                Prepared = true,
                Published = image.IsConsumed,
                SourceOwnersExact = owners,
                ExportsExact = exactExports,
                Exports = exports.Select(value => new { value.Function, value.Arity }),
                DeclaredImportModules = image.RegistryModuleDependencies,
                SelectedModules = runtime.LibrarySelection.Modules.Select(value => new { value.Module, value.Backend }),
                ImageExecuted = false,
                StrictDependencyClosureClaim = false,
                PriorCallerFramesOpaqueAbsenceClaim = false,
                CompatibilityPromotion = false
            })
        );
    }
}
