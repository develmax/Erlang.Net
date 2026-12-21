using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.NifNativeBackend;

internal static class NifVersionDriver
{
    internal static async Task Run(string[] arguments, bool normalNativePhysical697 = false)
    {
        NifNativeHarness.Require((OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) && arguments.Length == 3);
        bool linux = OperatingSystem.IsLinux();
        string admissionPath = Path.GetFullPath(arguments[0]);
        Verify(admissionPath, arguments[1]);
        using var document = JsonDocument.Parse(File.ReadAllBytes(admissionPath));
        JsonElement plan = document.RootElement;
        string status = Text(plan, NifVersionDriverNames.StatusField);
        bool module690 = status == NifModuleTextNames.Admission;
        if (normalNativePhysical697)
            NifNativeHarness.Require(!module690
                && Text(plan, NifVersionDriverNames.IdField) == NormalNativePhysicalNames.NativeCase);
        NifNativeHarness.Require(module690 || status == NifVersionDriverNames.Admission);
        string subject = module690 ? Module690(Text(plan, NifModuleTextNames.CaseField)) : NifVersionDriverNames.Module;
        string observer = module690 ? NifModuleTextNames.Observer : NifVersionDriverNames.Observer;
        if (module690)
            NifNativeHarness.Require(Text(plan, NifModuleTextNames.CallingModuleField) == subject
                && Text(plan, NifVersionDriverNames.IdField) == NifModuleTextNames.NativeCase);
        NifNativeHarness.Require(Text(plan, NifVersionDriverNames.PinField) == NifVersionDriverNames.Pin);
        string route = Text(plan, NifVersionDriverNames.RouteField);
        NifNativeHarness.Require(route is NifVersionDriverNames.Reviewed or NifVersionDriverNames.Ordinary);
        string library = Text(plan, NifVersionDriverNames.LibraryPathField);
        string libraryHash = Text(plan, NifVersionDriverNames.LibrarySha256Field);
        string suffix = linux ? NifVersionDriverNames.LinuxSuffix : NifVersionDriverNames.NativeSuffix;
        NifNativeHarness.Require(library.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        string build = Text(plan, NifVersionDriverNames.BuildReceiptPathField);
        string buildHash = Text(plan, NifVersionDriverNames.BuildReceiptSha256Field);
        Verify(library, libraryHash);
        Verify(build, buildHash);
        using var buildDocument = JsonDocument.Parse(File.ReadAllBytes(build));
        NifNativeHarness.Require(Text(buildDocument.RootElement, NifVersionDriverNames.StatusField) == (linux ? NifVersionDriverNames.LinuxBuildStatus : NifVersionDriverNames.BuildStatus));
        JsonElement image = buildDocument.RootElement.GetProperty(NifVersionDriverNames.ImagesField).EnumerateArray()
            .Single(row => Text(row, NifVersionDriverNames.IdField) == Text(plan, NifVersionDriverNames.IdField));
        NifNativeHarness.Require(Text(image.GetProperty(NifVersionDriverNames.LibraryField), NifVersionDriverNames.Sha256Field) == libraryHash);
        NifNativeHarness.Require(Text(image.GetProperty(NifVersionDriverNames.LibraryField), NifVersionDriverNames.PathField) == library);
        string? bridgePath = null;
        string? bridgeHash = null;
        string? bridgeReceipt = null;
        string? bridgeReceiptHash = null;
        if (linux)
        {
            bridgePath = Text(plan, NifVersionDriverNames.BridgePathField);
            bridgeHash = Text(plan, NifVersionDriverNames.BridgeSha256Field);
            bridgeReceipt = Text(plan, NifVersionDriverNames.BridgeBuildReceiptPathField);
            bridgeReceiptHash = Text(plan, NifVersionDriverNames.BridgeBuildReceiptSha256Field);
            Verify(bridgePath, bridgeHash);
            Verify(bridgeReceipt, bridgeReceiptHash);
            JsonElement bridge = buildDocument.RootElement.GetProperty(NifVersionDriverNames.BridgeField);
            NifNativeHarness.Require(Text(bridge.GetProperty(NifVersionDriverNames.LibraryField), NifVersionDriverNames.PathField) == bridgePath);
            NifNativeHarness.Require(Text(bridge.GetProperty(NifVersionDriverNames.LibraryField), NifVersionDriverNames.Sha256Field) == bridgeHash);
            NifNativeHarness.Require(Text(bridge.GetProperty(NifVersionDriverNames.BuildReceiptField), NifVersionDriverNames.PathField) == bridgeReceipt);
            NifNativeHarness.Require(Text(bridge.GetProperty(NifVersionDriverNames.BuildReceiptField), NifVersionDriverNames.Sha256Field) == bridgeReceiptHash);
            using var bridgeDocument = JsonDocument.Parse(File.ReadAllBytes(bridgeReceipt));
            NifNativeHarness.Require(Text(bridgeDocument.RootElement, NifVersionDriverNames.StatusField) == NifVersionDriverNames.LinuxBridgeBuildStatus);
            NifNativeHarness.Require(Text(bridgeDocument.RootElement, NifVersionDriverNames.PinField) == NifVersionDriverNames.Pin);
            NifNativeHarness.Require(Text(bridgeDocument.RootElement, NifVersionDriverNames.BridgePathField) == bridgePath);
            NifNativeHarness.Require(Text(bridgeDocument.RootElement, NifVersionDriverNames.BridgeSha256Field) == bridgeHash);
        }
        JsonElement[] beams = plan.GetProperty(NifVersionDriverNames.BeamsField).EnumerateArray().ToArray();
        NifNativeHarness.Require(beams.Length == 2);
        foreach (JsonElement beam in beams)
            Verify(Text(beam, NifVersionDriverNames.PathField), Text(beam, NifVersionDriverNames.Sha256Field));
        string output = Path.GetFullPath(arguments[2]);
        NifNativeHarness.Require(!Directory.Exists(output));
        Directory.CreateDirectory(output);
        var errors = new List<string>();
        ProcessRuntime? runtime = null;
        ModuleCodeImage? imageOwner = null;
        bool observed = false;
        bool imageRetired = false;
        bool runtimeClosed = false;
        try
        {
            runtime = new ProcessRuntime();
            ProcessRuntime owner = runtime;
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                owner,
                (registry, scope) =>
            {
                var dependencies = new BeamDependencySelection([subject, observer]);
                var prepared = beams.Select(beam => scope.Prepare(() => registry.PrepareBeam(File.ReadAllBytes(Text(beam, NifVersionDriverNames.PathField)), dependencies))).ToArray();
                NifNativeHarness.Require(prepared.Select(image => image.Name).ToHashSet(StringComparer.Ordinal).SetEquals([subject, observer]));

                return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
                {
                    NifNativeHarness.Require(registry.PublishPreparedBeam(prepared).Status == BeamPublicationStatus.Published);
                    foreach (var preparedImage in prepared)
                        foreach (var export in registry.Exports.Where(export => export.Module == preparedImage.Name))
                            NifNativeHarness.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), preparedImage));
                });
            }
            );
            imageOwner = owner.Modules.CurrentCodeImage(subject)
                ?? throw new InvalidOperationException(NifNativeHarnessNames.Broken);
            if (route == NifVersionDriverNames.Reviewed)
                owner.Modules.InstallReviewedNativeExecutionPolicy(path =>
                {
                    NifNativeHarness.Require(path == library);

                    return new NifNativeReviewedBasicAbi(
                        library,
                        libraryHash,
                        buildHash,
                        bridgePath,
                        bridgeHash
                    );
                });
            else if (linux)
                Verify(
                    Path.Combine(AppContext.BaseDirectory, NifNativeLinuxNamespaceNames.DefaultBridge),
                    bridgeHash!
                );
            await NifNativeHarness.Context(
                owner,
                async context =>
            {
                Term result = module690
                    ? await owner.Modules.Call(
                        context,
                        observer,
                        NifModuleTextNames.Capture,
                        Term.A(subject),
                        Term.String(library[..^suffix.Length])
                    )
                    : await owner.Modules.Call(
                        context,
                        observer,
                        NifVersionDriverNames.Entry,
                        Term.String(library[..^suffix.Length]),
                        context.Self
                    );
                File.WriteAllBytes(Path.Combine(output, NifVersionDriverNames.Observed), ExternalTermFormat.Encode(result));
                observed = true;
            }
            );
            if (normalNativePhysical697)
            {
                await NormalNativePhysicalChecks.RunLoaded(owner, imageOwner, libraryHash);
                File.WriteAllText(
                    Path.Combine(output, NormalNativePhysicalNames.Receipt),
                    JsonSerializer.Serialize(new { Passed = true, LibrarySha256 = libraryHash, Route = route })
                );
            }
        }
        catch (Exception error)
        {
            errors.Add(error.ToString());
        }
        finally
        {
            if (imageOwner is not null)
                try
                {
                    await imageOwner.NifBindings.RetireAsync().WaitAsync(NifNativeHarnessNames.Deadline);
                    imageRetired = true;
                }
                catch (Exception error)
                {
                    errors.Add(error.ToString());
                }
            if (runtime is not null)
                try
                {
                    await runtime.DisposeAsync();
                    runtimeClosed = true;
                }
                catch (Exception error)
                {
                    errors.Add(error.ToString());
                }
            try
            {
                Verify(admissionPath, arguments[1]);
                Verify(library, libraryHash);
                Verify(build, buildHash);
                if (linux)
                {
                    Verify(bridgePath!, bridgeHash!);
                    Verify(bridgeReceipt!, bridgeReceiptHash!);
                }
                foreach (JsonElement beam in beams)
                    Verify(Text(beam, NifVersionDriverNames.PathField), Text(beam, NifVersionDriverNames.Sha256Field));
            }
            catch (Exception error)
            {
                errors.Add(error.ToString());
            }
        }
        File.WriteAllText(
            Path.Combine(output, NifVersionDriverNames.Completion),
            JsonSerializer.Serialize(new
            {
                Passed = observed && imageRetired && runtimeClosed && errors.Count == 0,
                Route = route,
                ModuleText690 = module690,
                CallingModule = subject,
                OriginalBeamExecution = true,
                WholeRawOutcomeCaptured = observed,
                ImageRetired = imageRetired,
                RuntimeClosed = runtimeClosed,
                Errors = errors,
                FrameProjection = false,
                ApiDelta = 0,
                FullContractDelta = 0
            })
        );
        NifNativeHarness.Require(observed && imageRetired && runtimeClosed && errors.Count == 0);
    }

    private static string Module690(string name) => name switch
    {
        NifModuleTextNames.AsciiCase => NifModuleTextNames.AsciiModule,
        NifModuleTextNames.LatinLowerCase => NifModuleTextNames.LatinLowerModule,
        NifModuleTextNames.LatinQuotedCase => NifModuleTextNames.LatinQuotedModule,
        NifModuleTextNames.LatinDistinctCase => NifModuleTextNames.LatinDistinctModule,
        _ => throw new InvalidOperationException(NifNativeHarnessNames.Broken)
    };

    private static string Text(JsonElement value, string name) => value.GetProperty(name).GetString()
        ?? throw new InvalidOperationException(NifNativeHarnessNames.Broken);

    private static void Verify(string path, string hash)
    {
        NifNativeHarness.Require(Path.IsPathFullyQualified(path));
        NifNativeHarness.Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).Equals(hash, StringComparison.OrdinalIgnoreCase));
    }
}
