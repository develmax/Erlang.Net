using System.Text.Json;

internal static class InventoryModel
{
    internal const string Verified = "Verified";
    internal const string Unverified = "Unverified";
    internal const string Divergence = "Known divergence";
    internal const string Managed = "Fully managed C#";
    internal const string Partial = "Partially managed C#";
    internal const string Generated = "Generated C#";
    internal const string Beam = "BEAM-only";
    internal const string Native = "Native dependency";
    internal const string Stub = "Stub";
    internal const string Missing = "Missing";
    internal const string Compatible = "Verified compatible";
    internal const string NeedsVerification = "Needs verification";
    internal const string Known = "Known differences";
    internal const string Differential = "OriginalOtpComparison";

    internal static readonly string[] Metadata = ["module_info/0", "module_info/1"];

    internal sealed record Baseline(string Tag, string Commit);
    internal sealed record Application(
        string Name,
        string Version,
        string Directory,
        string? Descriptor,
        string[] Declared,
        string[] Applications
    );
    internal sealed record Image(
        string Name,
        string Beam,
        string Sha256,
        string[] Exports,
        string[] Imports,
        string[] NifErrorSites,
        string[] Builtins
    )
    {
        internal string[] Api => Sorted(Exports.Except(Metadata));
        internal string Directory => Beam[..Beam.IndexOf('/', Beam.IndexOf('/') + 1)];
    }
    internal sealed record Preloaded(string Name, string[] Exports);
    internal sealed record Capture(
        string Version,
        string Erts,
        string Os,
        int WordSize,
        Application[] Applications,
        string[] Available,
        string[] Snifs,
        Preloaded[] Preloaded,
        Image[] Modules,
        Image[] Supplementary
    );

    internal sealed record Declaration(string Name, int Arity)
    {
        internal string Signature => $"{Name}/{Arity}";
    }
    internal sealed record SourceModule(
        string Name,
        string Application,
        string Source,
        Declaration[] Exports
    );
    internal sealed record SourceInventory(
        string Tag,
        string Commit,
        SourceModule[] Modules,
        Declaration[] Bifs,
        string[] UnresolvedSources
    );
    internal sealed record Evidence(string Kind, string Path);
    internal sealed record Entry(
        string Module,
        string Function,
        int Arity,
        string Status,
        string Scope,
        Evidence[] Evidence
    )
    {
        internal string Signature => $"{Function}/{Arity}";
        internal string Key => $"{Module}:{Signature}";
    }
    internal sealed record Ledger(string Tag, string Commit, Entry[] Entries);

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    internal static T Read<T>(string path)
        => JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), ReadOptions)
            ?? throw new InvalidDataException(InventoryDiagnostics.FileMismatch(path));

    internal static string[] Sorted(IEnumerable<string> names) => names.Order(StringComparer.Ordinal).ToArray();

    internal static string Module(string mfa) => mfa[..mfa.IndexOf(':')];

    internal static string Signature(string mfa) => mfa[(mfa.IndexOf(':') + 1)..];

    internal static void Validate(
        Baseline baseline,
        Capture capture,
        SourceInventory sources,
        Ledger ledger,
        string oracle
    )
    {
        string release = capture.Version.Split('.')[0];
        string installed = File.ReadAllText(Path.Combine(
            oracle,
            "releases",
            release,
            "OTP_VERSION"
        )).Trim();
        if (baseline.Tag != "OTP-" + capture.Version || installed != capture.Version
            || sources.Tag != baseline.Tag || sources.Commit != baseline.Commit
            || ledger.Tag != baseline.Tag || ledger.Commit != baseline.Commit
            || capture.Os != "win32" || capture.WordSize != sizeof(long))
            throw new InvalidDataException(InventoryDiagnostics.Baseline);
        if (!Sorted(sources.Bifs.Select(item => item.Signature)).SequenceEqual(Sorted(capture.Snifs)))
            throw new InvalidDataException(InventoryDiagnostics.Bifs);
        CheckSet(capture.Snifs);
        CheckSet(capture.Available);
        CheckSet(capture.Applications.Select(item => item.Name));
        CheckSet(capture.Applications.Select(item => item.Directory));
        CheckSet(capture.Preloaded.Select(item => item.Name));
        CheckSet(capture.Modules.Concat(capture.Supplementary).Select(item => item.Name));
        CheckSet(capture.Modules.Concat(capture.Supplementary).Select(item => item.Beam));
        CheckSet(ledger.Entries.Select(item => item.Key));
        if (capture.Applications.Length == 0 || capture.Modules.Length == 0 || capture.Preloaded.Length == 0
            || capture.Snifs.Length == 0 || !Sorted(capture.Modules.Select(row => row.Name)).SequenceEqual(capture.Available))
            throw new InvalidDataException(InventoryDiagnostics.Admission);

        foreach (var module in capture.Modules.Concat(capture.Supplementary))
        {
            CheckSet(module.Exports);
            CheckSet(module.Imports);
            CheckSet(module.Builtins);
            CheckSet(module.NifErrorSites);
            if (module.Builtins.Except(module.Exports).Any() || Metadata.Except(module.Exports).Any()
                || !module.Beam.EndsWith("/" + module.Name + ".beam", StringComparison.Ordinal))
                throw new InvalidDataException(InventoryDiagnostics.Admission);
        }
        foreach (var item in capture.Preloaded)
        {
            if (!item.Exports.SequenceEqual(capture.Modules.Single(m => m.Name == item.Name).Exports))
                throw new InvalidDataException(InventoryDiagnostics.Admission);
        }
        foreach (var app in capture.Applications)
        {
            CheckSet(app.Declared);
            if (app.Directory != $"lib/{app.Name}-{app.Version}"
                || app.Descriptor is not null && app.Descriptor != $"{app.Directory}/ebin/{app.Name}.app")
                throw new InvalidDataException(InventoryDiagnostics.Admission);
        }
        foreach (var image in capture.Modules)
        {
            if (!capture.Applications.Any(app => image.Beam == $"{app.Directory}/ebin/{image.Name}.beam"))
                throw new InvalidDataException(InventoryDiagnostics.Admission);
        }
        if (ledger.Entries.Any(row => row.Status is not (Compatible or NeedsVerification or Known)))
            throw new InvalidDataException(InventoryDiagnostics.Registrations);
    }

    private static void CheckSet(IEnumerable<string> names)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (names.Any(name => string.IsNullOrEmpty(name) || !seen.Add(name)))
            throw new InvalidDataException(InventoryDiagnostics.Admission);
    }
}
