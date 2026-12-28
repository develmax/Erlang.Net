using static InventoryModel;

internal sealed record ReportInputs(
    Baseline Baseline,
    Capture Capture,
    SourceInventory Sources,
    DistributionFiles Files,
    RegistrationCapture Registrations,
    GeneratedRegistrations Translations,
    Dictionary<string, BeamProbe> Prepared,
    EvidenceIndex Evidence,
    DependencyPlan Plan,
    HashSet<string> Registered
)
{
    internal static async Task<ReportInputs> Load(
        string repository,
        string oracle,
        string captureFile,
        string sourceFile
    )
    {
        var baseline = Read<Baseline>(Path.Combine(repository, "reference-baseline.json"));
        var ledger = Read<Ledger>(Path.Combine(repository, "docs/mfa-compatibility.json"));
        var sources = Read<SourceInventory>(sourceFile);
        var capture = Read<Capture>(captureFile);
        Validate(
            baseline,
            capture,
            sources,
            ledger,
            oracle
        );
        var files = DistributionFiles.Load(repository, oracle, capture);
        var evidence = new EvidenceIndex(repository, ledger);
        var selections = await RegistrationCapture.Capture(capture.Available);
        if (!selections.Readiness.SetEquals(ledger.Entries.Select(item => item.Key)))
            throw new InvalidDataException(InventoryDiagnostics.Registrations);

        var registrations = selections.Runtime.Concat(selections.Managed).Concat(selections.Host)
            .Concat(selections.Readiness).Concat(selections.Catalog).ToHashSet(StringComparer.Ordinal);
        var exports = capture.Modules.SelectMany(m => m.Exports.Select(signature => $"{m.Name}:{signature}")).ToHashSet(StringComparer.Ordinal);
        string[] unexpected = Sorted(registrations.Except(exports));
        if (unexpected.Length > 0)
            throw new InvalidDataException(InventoryDiagnostics.RuntimeOnly(unexpected));
        var plan = new DependencyPlan(capture.Modules, registrations);
        var prepared = await BeamProbe.Capture(files.Images);

        return new(
            baseline,
            capture,
            sources,
            files,
            selections,
            GeneratedRegistrations.ReadManifest(
                repository,
                baseline,
                capture,
                files,
                selections
            ),
            prepared,
            evidence,
            plan,
            registrations
        );
    }
}
