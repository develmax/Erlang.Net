using static InventoryModel;

internal sealed class ModuleReport
{
    public string Name => Original.Name;
    public string Application { get; }
    public string Implementation { get; }
    public GeneratedRegistrations.Entry? GeneratedSource { get; }
    public string Verification { get; }
    public int ApiCount { get; }
    public int DirectRegistrations { get; }
    public int MissingDirect => ApiCount - DirectRegistrations;
    public bool CompleteRegistration => ApiCount > 0 && MissingDirect == 0;
    public string[] MissingDirectMfa { get; }
    public string? StubSignal => OriginalPreparation?.Unbound.Length > 0 ? Stub : null;
    public string? BeamRequirement { get; }
    public string? StrictStartup { get; }
    public string? ExternalRuntime => null;
    public bool Preloaded { get; }
    public bool Declared { get; }
    public string[] SourcePaths { get; }
    public string? InstalledSource { get; }
    public string? VendorSource { get; }
    public string? Schema { get; }
    public string? VendorBeam { get; }
    public string[] SourceOnlyDeclarations { get; }
    public string[] ImageOnlyExports { get; }
    public string[] StaticNatives { get; }
    public string[] NativeOnlyBehindBeam { get; }
    public string[] NativeSignals { get; }
    public string? NativeDependency => NativeSignals.Length > 0 ? Native : null;
    public string[] DefaultRuntime { get; }
    public string[] ReadinessRegistry { get; }
    public string[] CatalogAdditions { get; }
    public string[] SelectedManaged { get; }
    public string[] ManagedNativePrimitives { get; }
    public string[] HostComponent { get; }
    public string[]? StartupRequires { get; }
    public string[]? StartupAssemblies { get; }
    public string[]? StartupBlockers { get; }
    public string[] VerifiedMfa { get; }
    public string[] DivergentMfa { get; }
    public string[] PendingInLedger { get; }
    public string[] EarlierBaselineInScope { get; }
    public string[] DifferentialInLedger { get; }
    public string? ComparisonTool { get; }
    public int UnverifiedMfa => ApiCount - VerifiedMfa.Length - DivergentMfa.Length;
    public int? DependencyGroup { get; }
    public string[] MissingImportedModules { get; }
    public int CallersAwaitingRegistrations { get; }
    public Image Original { get; }
    public BeamProbe? OriginalPreparation { get; }

    internal ModuleReport(
        Image image,
        Application app,
        SourceModule[] tagged,
        ReportInputs inputs
    )
    {
        Original = image;
        Application = app.Name;
        ApiCount = image.Api.Length;
        Declared = app.Declared.Contains(Name, StringComparer.Ordinal);
        Preloaded = inputs.Capture.Preloaded.Any(item => item.Name == Name);
        string[] declarations = tagged.SelectMany(item => item.Exports.Select(f => f.Signature)).Distinct().ToArray();
        SourcePaths = Sorted(tagged.Select(entry => entry.Source));
        InstalledSource = inputs.Files.Sources.GetValueOrDefault(Name);
        VendorSource = inputs.Files.VendorSources.GetValueOrDefault(Name);
        Schema = inputs.Files.InputSyntax.GetValueOrDefault(Name);
        VendorBeam = inputs.Files.VendorImages.GetValueOrDefault(Name);
        SourceOnlyDeclarations = Sorted(declarations.Except(Original.Exports));
        ImageOnlyExports = Sorted(image.Api.Except(declarations));
        OriginalPreparation = inputs.Prepared.GetValueOrDefault(Name);

        var selected = inputs.Registrations;

        string[] Match(HashSet<string> observations) => image.Api.Where(sig => observations.Contains($"{Name}:{sig}")).ToArray();

        DefaultRuntime = Match(selected.Runtime);
        ReadinessRegistry = Match(selected.Readiness);
        CatalogAdditions = Match(selected.Catalog);
        SelectedManaged = Match(selected.Managed);
        ManagedNativePrimitives = Match(selected.Native);
        HostComponent = Match(selected.Host);
        string[] direct = Match(inputs.Registered);
        DirectRegistrations = direct.Length;
        MissingDirectMfa = Sorted(image.Api.Except(direct));
        StrictStartup = !selected.Strict.Available ? null : selected.Strict.Modules.Contains(Name) ? "Selected" : "Outside request";
        StartupRequires = selected.Requires.GetValueOrDefault(Name);
        StartupAssemblies = selected.Assemblies.GetValueOrDefault(Name);
        BeamRequirement = ApiCount == 0 ? "Metadata only" : DirectRegistrations == 0 ? "Original BEAM required"
            : MissingDirect > 0 ? "Original BEAM required for unregistered exports"
            : StartupRequires is not null && StartupAssemblies is null ? "Missing Managed dependencies"
            : "Transitive dispatch unverified";

        StartupBlockers = StartupRequires is null ? null : Sorted(StartupRequires.Except(selected.Assemblies.Keys));
        StaticNatives = Sorted(inputs.Capture.Snifs.Where(item => Module(item) == Name).Select(Signature));
        NativeOnlyBehindBeam = Sorted((OriginalPreparation?.Captured ?? []).Except(Match(inputs.Registered)));

        var signals = new List<string>();
        if (image.Builtins.Length > 0)
            signals.Add("erlang:is_builtin/3");
        if (image.Imports.Contains("erlang:load_nif/2"))
            signals.Add("erlang:load_nif/2");
        if (image.Imports.Contains("erlang:open_port/2"))
            signals.Add("erlang:open_port/2");
        if (image.NifErrorSites.Length > 0)
            signals.Add("nif_error call site");
        NativeSignals = signals.ToArray();
        Entry[] ledger = inputs.Evidence.LedgerEntries.GetValueOrDefault(Name) ?? [];
        VerifiedMfa = Sorted(ledger.Where(row => row.Status == Compatible).Select(row => row.Signature));
        DivergentMfa = Sorted(ledger.Where(row => row.Status == Known).Select(row => row.Signature));
        PendingInLedger = Sorted(ledger.Where(row => row.Status == NeedsVerification).Select(row => row.Signature));
        EarlierBaselineInScope = Sorted(ledger.Where(row => row.Scope.Contains("29.1.1", StringComparison.Ordinal)).Select(row => row.Signature));
        DifferentialInLedger = Sorted(ledger.Where(row => row.Evidence.Any(item => item.Kind == Differential)).Select(row => row.Signature));
        ComparisonTool = inputs.Evidence.Tool(Name);

        DependencyGroup = inputs.Plan.Order.TryGetValue(Name, out int group) ? group : null;
        MissingImportedModules = inputs.Plan.BlockedBy[Name];
        CallersAwaitingRegistrations = inputs.Plan.Callers.GetValueOrDefault(Name)?.Count ?? 0;
        Verification = DivergentMfa.Length > 0 ? Divergence : ApiCount > 0 && VerifiedMfa.Length == ApiCount ? Verified : Unverified;
        // A registry and a per-MFA ledger do not attest to a standalone, stub-free execution path.
        GeneratedSource = inputs.Translations.Modules.GetValueOrDefault(Name);
        Implementation = GeneratedSource is not null ? Generated
            : DirectRegistrations > 0 ? Partial : VendorBeam is not null ? Beam : Missing;
    }
}
