using System.Text.Json;
using System.Text.Json.Serialization;
using Erlang;
using Erlang.Otp;
using static InventoryModel;

internal sealed class InventoryReport
{
    internal const string DataFile = "otp-runtime-inventory.json";
    private const string Document = "OTP_RUNTIME_INVENTORY.md";

    private readonly ReportInputs inputs;
    internal readonly ModuleReport[] Modules;
    internal readonly ApplicationReport[] Applications;
    internal readonly SourceModule[] SourceOnly;
    internal readonly string[] PreloadedApi;
    internal readonly string[] NativeOutsideExports;
    internal readonly string[] BuiltinsOutsideSnifs;
    internal readonly string[] EmbeddedImages;
    internal readonly string[] VerifiedModules;

    internal InventoryReport(ReportInputs data)
    {
        inputs = data;
        var release = inputs.Capture;
        var apps = release.Applications.ToDictionary(app => app.Directory, StringComparer.Ordinal);
        var sources = inputs.Sources.Modules.ToLookup(row => (row.Application, row.Name));
        Modules = release.Modules.OrderBy(image => image.Name, StringComparer.Ordinal)
            .Select(image => new ModuleReport(
                image,
                apps[image.Directory],
                sources[(apps[image.Directory].Name, image.Name)].ToArray(),
                inputs
            )).ToArray();
        Applications = release.Applications.OrderBy(app => app.Name, StringComparer.Ordinal)
            .Select(app => new ApplicationReport(app, Modules.Where(m => m.Application == app.Name).ToArray(), inputs.Files)).ToArray();
        var moduleIds = Modules.Select(row => (row.Application, row.Name)).ToHashSet();
        SourceOnly = data.Sources.Modules.Where(row => !moduleIds.Contains((row.Application, row.Name))).ToArray();
        PreloadedApi = Sorted(release.Preloaded.SelectMany(row => row.Exports.Except(Metadata).Select(sig => $"{row.Name}:{sig}")));
        var exports = release.Modules.SelectMany(m => m.Exports.Select(sig => $"{m.Name}:{sig}")).ToHashSet(StringComparer.Ordinal);
        NativeOutsideExports = Sorted(release.Snifs.Except(exports));
        BuiltinsOutsideSnifs = Sorted(release.Modules.SelectMany(m => m.Builtins.Select(f => $"{m.Name}:{f}")).Except(release.Snifs));
        EmbeddedImages = Sorted(typeof(ProcessRuntime).Assembly.GetManifestResourceNames().Where(resource => resource.EndsWith(".beam", StringComparison.Ordinal)));
        VerifiedModules = Sorted(Modules.Where(row => row.Verification == Verified).Select(row => row.Name));
    }

    private object Totals()
    {
        var release = inputs.Capture;
        var assemblies = inputs.Registrations;

        int Api(IEnumerable<string> keys) => keys.Count(key => !Metadata.Contains(Signature(key)));

        return new
        {
            ApplicationDirectories = Applications.Length,
            ApplicationsWithDescriptor = Applications.Count(row => row.Original.Descriptor is not null),
            ApplicationsWithImages = Applications.Count(row => row.Modules > 0),
            ApplicationsWithDirectRegistrations = Applications.Count(row => row.Registered > 0),
            FullyManagedApplications = Applications.Count(row => row.Modules > 0 && row.FullyManaged == row.Modules),
            DeclaredModules = Applications.Sum(row => row.Original.Declared.Length),
            UndeclaredImages = Applications.Sum(row => row.Undeclared.Length),
            DeclaredWithoutImage = Applications.Sum(row => row.DeclaredWithoutImage.Length),
            OriginalModules = Modules.Length,
            MetadataOnlyModules = Modules.Count(row => row.ApiCount == 0),
            PackagedModules = inputs.Files.Images.Count,
            InstalledErlangSources = Modules.Count(row => row.InstalledSource is not null),
            MatchedVendorErlangSources = Modules.Count(row => row.InstalledSource is not null && row.VendorSource is not null),
            SourceInventoryRows = inputs.Sources.Modules.Length,
            SourceOnlyNames = SourceOnly.Select(row => row.Name).Distinct().Count(),
            SourceOnlyRows = SourceOnly.Length,
            ImageOnlyNames = Modules.Count(row => row.SourcePaths.Length == 0),
            ExportedMfa = Modules.Sum(row => row.Original.Exports.Length),
            NonMetadataMfa = Modules.Sum(row => row.ApiCount),
            PreloadedModules = release.Preloaded.Length,
            PreloadedApi = PreloadedApi.Length,
            StaticNatives = release.Snifs.Length,
            NativeOutsideExportTables = NativeOutsideExports.Length,
            Builtins = Modules.Sum(row => row.Original.Builtins.Length),
            BuiltinsOutsideSnifs = BuiltinsOutsideSnifs.Length,
            Imports = Modules.Sum(row => row.Original.Imports.Length),
            OriginalPreparationPassed = inputs.Prepared.Values.Count(row => row.Prepared),
            OriginalPreparationRefused = inputs.Prepared.Values.Count(row => !row.Prepared),
            CapturedNativeBindings = inputs.Prepared.Values.Sum(row => row.Captured.Length),
            NativeOnlyBehindBeam = Modules.Sum(row => row.NativeOnlyBehindBeam.Length),
            UnboundNativeStubs = inputs.Prepared.Values.Sum(row => row.Unbound.Length),
            NativeSignalModules = Modules.Count(row => row.NativeDependency is not null),
            NifErrorCallers = Modules.Sum(row => row.Original.NifErrorSites.Length),
            NifErrorExportedCallers = Modules.Sum(row => row.Original.NifErrorSites.Intersect(row.Original.Exports).Count()),
            DefaultRuntimeMfa = Api(assemblies.Runtime),
            ReadinessMfa = Api(assemblies.Readiness),
            ExplicitManagedModules = assemblies.Assemblies.Count,
            AdmittedManagedChoices = assemblies.Requires.Count,
            ExplicitManagedMfa = Api(assemblies.Managed),
            HostComponentMfa = Api(assemblies.Host),
            CatalogAdditionalMfa = Api(assemblies.Catalog),
            DirectUnionMfa = Modules.Sum(row => row.DirectRegistrations),
            MissingDirectMfa = Modules.Sum(row => row.MissingDirect),
            CompleteRegistration = Modules.Count(row => row.CompleteRegistration),
            PartialRegistration = Modules.Count(row => row.DirectRegistrations > 0 && !row.CompleteRegistration),
            FullyManaged = Modules.Count(row => row.Implementation == Managed),
            PartiallyManaged = Modules.Count(row => row.Implementation == Partial),
            RegisteredModules = Modules.Count(row => row.DirectRegistrations > 0),
            GeneratedCSharp = Modules.Count(row => row.Implementation == Generated),
            GeneratedMfa = Modules.Where(row => row.Implementation == Generated).Sum(row => row.DirectRegistrations),
            BeamOnly = Modules.Count(row => row.Implementation == Beam),
            MissingModules = Modules.Count(row => row.Implementation == Missing),
            NotImplementedMarkers = inputs.Evidence.Markers["NotImplementedException"].Length,
            UnsupportedMarkersInManagedLibraries = inputs.Evidence.Markers["NotSupportedException"].Length,
            FunctionalStubCount = (int?)null,
            VerifiedInLedger = Modules.Sum(row => row.VerifiedMfa.Length),
            Unverified = Modules.Sum(row => row.UnverifiedMfa),
            NeedsVerificationInLedger = Modules.Sum(row => row.PendingInLedger.Length),
            KnownDivergence = Modules.Sum(row => row.DivergentMfa.Length),
            DifferentialInLedger = Modules.Sum(row => row.DifferentialInLedger.Length),
            EarlierBaselineInScope = Modules.Sum(row => row.EarlierBaselineInScope.Length),
            CompleteLedgerModules = VerifiedModules.Length,
            SupplementaryImages = release.Supplementary.Length,
            SupplementaryApi = release.Supplementary.Sum(row => row.Api.Length)
        };
    }

    private object Data()
    {
        var release = inputs.Capture;
        var assemblies = new[] { typeof(ProcessRuntime).Assembly, typeof(Term).Assembly, typeof(OtpModules).Assembly, typeof(CodeModule).Assembly, typeof(KernelModules).Assembly };

        return new
        {
            inputs.Baseline,
            release.Os,
            release.WordSize,
            release.Erts,
            Assemblies = assemblies.Distinct().Select(assembly => new
            {
                Name = assembly.GetName().Name,
                Sha256 = DistributionFiles.Digest(assembly.Location)
            }),
            EmbeddedImages,
            StrictStartup = inputs.Registrations.Strict,
            StartupProfiles = inputs.Registrations.Profiles,
            GeneratedManifestSha256 = inputs.Translations.ManifestSha256,
            Scope = new
            {
                Primary = "Installed lib/*/ebin/*.beam, independently checked against code:all_available/0",
                Metadata,
                Verification = "Only docs/mfa-compatibility.json for the readiness registry. No fresh per-function certification.",
                Registrations = "Union of separate public configurations before calling exports. Private primitive bindings are excluded.",
                ManagedSelection = "Successful explicit selections with Managed owners. Embedded helpers, transitive calls and complete behavior require separate tests.",
                ManagedOnly = "No independent full-module managed-only attestations consumed.",
                Generated = "Direct OTP translations require matching source, BEAM, generated output, compiled type and startup exports. Execution and compatibility are separate.",
                ExternalOtp = "The oracle runs only during capture. Calls from registered implementations were not exhaustively traced.",
                Stub = "Unbound native stubs apply only to the tested provider profile. Functional stub count is unknown.",
                Native = "Static markers at the original module boundary. Opaque transitive dependencies are outside this count.",
                DependencyPlan = "Original imports to missing direct registrations, grouped by cycles. Dynamic apply, callbacks and execution reachability need review."
            },
            Totals = Totals(),
            VerifiedModules,
            NativeOutsideExports,
            BuiltinsOutsideSnifs,
            inputs.Plan.ImportsOutsideExportTables,
            Applications,
            Modules,
            DependencyGroups = inputs.Plan.Groups,
            SourceOnly = SourceOnly.Select(row => new
            {
                row.Application,
                row.Name,
                row.Source,
                ExplicitExports = Sorted(row.Exports.Select(item => item.Signature))
            }),
            inputs.Sources.UnresolvedSources,
            Supplementary = release.Supplementary.Select(row => new
            {
                Original = row,
                VendorBeam = inputs.Files.VendorImages.GetValueOrDefault(row.Name),
                VendorSource = inputs.Files.VendorSources.GetValueOrDefault(row.Name)
            }),
            inputs.Evidence.Markers
        };
    }

    internal void Write(string directory, bool check)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            NewLine = "\n",
            Converters = { new SignatureArrayWriter() }
        };
        if (!check)
            Directory.CreateDirectory(directory);

        void Emit(string filename, string content)
        {
            string path = Path.Combine(directory, filename);
            if (!check)
            {
                File.WriteAllText(path, content);

                return;
            }
            if (!File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != content)
                throw new InvalidDataException(InventoryDiagnostics.Drift(filename));
        }

        Emit(DataFile, JsonSerializer.Serialize(Data(), options) + "\n");
        Emit(Document, InventoryMarkdown.Render(this, inputs).ReplaceLineEndings("\n"));
        Console.WriteLine(JsonSerializer.Serialize(Totals(), options));
    }

    private sealed class SignatureArrayWriter : JsonConverter<string[]>
    {
        public override string[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => JsonSerializer.Deserialize<string[]>(ref reader)!;

        public override void Write(Utf8JsonWriter writer, string[] value, JsonSerializerOptions options)
            => writer.WriteRawValue(JsonSerializer.SerializeToUtf8Bytes(value));
    }
}
