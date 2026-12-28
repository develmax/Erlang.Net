using System.Text;
using static InventoryModel;

internal static class InventoryMarkdown
{
    private const int DependencyLeaders = 16;

    internal static string Render(InventoryReport report, ReportInputs inputs)
    {
        var output = new StringBuilder();
        var rows = report.Modules;
        var apps = report.Applications;
        var release = inputs.Capture;

        int Count(string implementation) => rows.Count(row => row.Implementation == implementation);
        int total = rows.Sum(row => row.ApiCount);
        int exported = rows.Sum(row => row.Original.Exports.Length);
        int registered = rows.Sum(row => row.DirectRegistrations);
        int verified = rows.Sum(row => row.VerifiedMfa.Length);
        int known = rows.Sum(row => row.DivergentMfa.Length);
        int pending = rows.Sum(row => row.PendingInLedger.Length);
        int historical = rows.Sum(row => row.EarlierBaselineInScope.Length);
        int metadataOnly = rows.Count(row => row.ApiCount == 0);

        output.AppendLine("# OTP runtime inventory");
        output.AppendLine();
        output.AppendLine($"Windows x64, **{inputs.Baseline.Tag}** at `{inputs.Baseline.Commit}`, ERTS {release.Erts}. " +
            $"[Machine report]({InventoryReport.DataFile}) · [Regeneration and interpretation](../../tools/Validation/Erlang.OtpInventory/README.md).");
        output.AppendLine();
        output.AppendLine("## Coverage");
        output.AppendLine();
        output.AppendLine($"The installed distribution has **{apps.Length} library directories**, {apps.Count(row => row.Original.Descriptor is not null)} application descriptors and {apps.Count(row => row.Modules > 0)} libraries with primary images. " +
            $"Its {rows.Length} primary modules export {exported} functions including {exported - total} generated module_info entries. The API denominator is **{total}** after excluding exactly module_info/0 and module_info/1.");
        output.AppendLine();
        output.AppendLine("| Measure | Count |");
        output.AppendLine("| --- | ---: |");
        output.AppendLine($"| Complete C# ports with separate standalone acceptance | {Count(Managed)} |");
        output.AppendLine($"| All modules with direct C# registrations | {rows.Count(row => row.DirectRegistrations > 0)} |");
        output.AppendLine($"| Handwritten or host registrations with partial acceptance | {Count(Partial)} |");
        output.AppendLine($"| Generated C# modules selected by the measured profiles | {Count(Generated)} |");
        output.AppendLine($"| Direct API entries in generated modules | {rows.Where(row => row.Implementation == Generated).Sum(row => row.DirectRegistrations)} |");
        output.AppendLine($"| Complete nonempty registration sets across both groups | {rows.Count(row => row.CompleteRegistration)} |");
        output.AppendLine($"| BEAM-only at the public module boundary | {Count(Beam)} |");
        output.AppendLine($"| Primary modules missing both direct registration and packaged image | {Count(Missing)} |");
        output.AppendLine($"| Direct registered MFA union across separate profiles | {registered} |");
        output.AppendLine($"| Primary MFA without a direct registration | {total - registered} |");
        output.AppendLine($"| Verified compatible in the readiness ledger | {verified} |");
        output.AppendLine($"| Known divergence in the readiness ledger | {known} |");
        output.AppendLine($"| Unverified, excluding known divergences | {total - verified - known} |");
        output.AppendLine($"| Original modules with static native dependency signals | {rows.Count(row => row.NativeDependency is not null)} |");
        output.AppendLine($"| Unbound native stubs under RegisterCatalog alone | {inputs.Prepared.Values.Sum(row => row.Unbound.Length)} |");
        output.AppendLine($"| NotImplementedException markers in managed library and runtime sources | {inputs.Evidence.Markers["NotImplementedException"].Length} |");
        output.AppendLine($"| NotSupportedException markers in managed library sources | {inputs.Evidence.Markers["NotSupportedException"].Length} |");
        output.AppendLine("| Exhaustive functional stub count | Unknown |");
        output.AppendLine();
        output.AppendLine($"The {apps.Count(row => row.Registered > 0)} libraries with direct registrations have no standalone certification in this report. " +
            $"The {metadataOnly} modules with only generated metadata remain in the primary total. " +
            $"The {pending} pending ledger entries and {total - verified - known - pending} exports outside the ledger make up the unverified set.");
        output.AppendLine();
        output.AppendLine("Each generated row binds its original source and BEAM to the [translation manifest](../../tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json), " +
            "the generated output digest, a compiled registration method and all measured startup exports. Registration and per-call verification are independent.");
        output.AppendLine();
        output.AppendLine($"Every API has a verified entry in the [readiness ledger](../mfa-compatibility.json) for {string.Join(", ", report.VerifiedModules.Select(name => $"`{name}`"))}. " +
            $"This records historical decisions for that registry. {historical} ledger scope strings explicitly mention OTP 29.1.1. Review their applicability to the current target before relying on them. " +
            "No ledger status changes or new compatibility claims follow from registration or image preparation.");
        output.AppendLine();
        output.AppendLine("## Original distribution");
        output.AppendLine();
        output.AppendLine($"The primary set is exactly `lib/*/ebin/*.beam` and matches `code:all_available/0` without the temporary capture module. " +
            $"The .app descriptors list {apps.Sum(row => row.Original.Declared.Length)} names. " +
            $"Additional primary images are {string.Join(", ", apps.Where(app => app.Undeclared.Length > 0).Select(app => $"{app.Name} ({app.Undeclared.Length})"))}. " +
            $"Installed extensions and examples contribute {release.Supplementary.Length} separate images and {release.Supplementary.Sum(row => row.Api.Length)} extra non-metadata exports.");
        output.AppendLine();
        output.AppendLine($"{release.Preloaded.Length} preloaded modules expose {report.PreloadedApi.Length} API signatures. Each live module_info export set matches its stored BEAM export table. " +
            $"The {release.Snifs.Length} static native signatures from system_info(snifs) match bif.tab, including quoted operators. {report.NativeOutsideExports.Length} are absent from the export tables. " +
            $"Additional is_builtin/3 signatures are {string.Join(", ", report.BuiltinsOutsideSnifs.Select(key => $"`{key}`"))}.");
        output.AppendLine();
        output.AppendLine($"The [source inventory](../otp-inventory.md) has {inputs.Sources.Modules.Length} declaration rows. " +
            $"{report.SourceOnly.Length} lack a primary image, including {report.SourceOnly.Count(row => row.Source.Contains("/doc/", StringComparison.Ordinal))} documentation rows. " +
            $"{rows.Count(row => row.SourcePaths.Length == 0)} primary modules have no matching source declaration row before preprocessing. " +
            $"Installed .erl files match the vendor copies for {rows.Count(row => row.InstalledSource is not null && row.VendorSource is not null)} modules. " +
            $"Modules without an installed .erl source are {string.Join(", ", rows.Where(row => row.InstalledSource is null).Select(row => $"`{row.Name}`"))}. Source-only names are outside the installed export denominator.");
        output.AppendLine();
        output.AppendLine("## Application and library inventory");
        output.AppendLine();
        output.AppendLine("| Library | Version | Declared | Primary | API | Direct MFA | Partial hand ports | Generated C# | BEAM-only | Verified MFA | Known |");
        output.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var app in apps)
        {
            string declared = app.Original.Descriptor is null ? "—" : app.Original.Declared.Length.ToString();

            output.AppendLine($"| {app.Name} | {app.Original.Version} | {declared} | {app.Modules} | {app.ApiCount} | {app.Registered} | {app.PartialManaged} | {app.GeneratedCSharp} | {app.BeamOnly} | {app.VerifiedMfa} | {app.DivergentMfa} |");
        }

        output.AppendLine();
        output.AppendLine("## Registration paths");
        output.AppendLine();
        output.AppendLine("Each column describes a separately measured profile. The union counts each MFA once. No single deployment is inferred from that union. " +
            "Default is a fresh ProcessRuntime. Ledger adds OtpModules. Selected uses explicit Managed choices in a closed startup request. Host loads public C# component registrations with missing startup dependencies still unresolved. Catalog adds the public native providers to a fresh runtime.");
        output.AppendLine();
        output.AppendLine("| Module | API | Default | Ledger | Selected | Host | Catalog additions | Union | Verified | Known |");
        output.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var row in rows.Where(row => row.DirectRegistrations > 0))
            output.AppendLine($"| {row.Name} | {row.ApiCount} | {row.DefaultRuntime.Length} | {row.ReadinessRegistry.Length} | {row.SelectedManaged.Length} | {row.HostComponent.Length} | {row.CatalogAdditions.Length} | {row.DirectRegistrations} | {row.VerifiedMfa.Length} | {row.DivergentMfa.Length} |");

        output.AppendLine();
        output.AppendLine($"Across separate startup profiles the public API selected {inputs.Registrations.Assemblies.Count} distinct modules out of {inputs.Registrations.Requires.Count} recognized module names. " +
            "Each profile selects one provider per module. The totals combine their distinct exports. A single VM may expose fewer functions.");
        output.AppendLine();
        output.AppendLine("| Profile | Local file server | Selected modules | Managed-only modules | Excluded choices |");
        output.AppendLine("| --- | --- | ---: | ---: | ---: |");
        foreach (var profile in inputs.Registrations.Profiles)
            output.AppendLine($"| `{profile.Name}` | {profile.LocalFileServer} | {profile.Modules.Length} | {profile.Strict.Modules.Length} | {profile.MissingDependencies.Count} |");

        output.AppendLine();
        output.AppendLine(inputs.Registrations.Strict.Available
            ? $"Strict Managed-only startup selected {inputs.Registrations.Strict.Modules.Length} distinct modules. Each profile matched its ordinary launch in exports, dependencies, assemblies and native delegates. Invocation requires separate tests."
            : "The inspected runtime lacks the strict Managed-only policy API. No fallback-free invocation is certified.");
        output.AppendLine($"The runtime assembly contains {report.EmbeddedImages.Length} BEAM resources. The registry scan checks source ownership. Embedded helper use and callback dispatch need execution tests.");
        output.AppendLine();
        foreach (var profile in inputs.Registrations.Profiles)
        {
            foreach (var (name, dependencies) in profile.MissingDependencies)
                output.AppendLine($"- In `{profile.Name}` the `{name}` choice needs {string.Join(", ", dependencies.Select(item => $"`{item}`"))}.");
        }

        output.AppendLine();
        output.AppendLine("## Original backend admission");
        output.AppendLine();
        output.AppendLine($"{inputs.Files.Images.Count} packaged primary images match the installed bytes and catalog digests. " +
            $"Preparation with RegisterCatalog and no separate driver or regex provider passed {inputs.Prepared.Values.Count(row => row.Prepared)} of {inputs.Prepared.Count}. " +
            $"The prepared images captured {inputs.Prepared.Values.Sum(row => row.Captured.Length)} primitive bindings. " +
            $"{rows.Sum(row => row.NativeOnlyBehindBeam.Length)} bindings have no public C# registration in the measured union. " +
            "All prepared images were disposed without publication or on_load. See [configured catalog validation](../../tools/Validation/Erlang.OtpCatalogValidation/README.md) for the additional providers.");
        output.AppendLine();
        foreach (var row in rows.Where(row => row.OriginalPreparation is { Prepared: false }))
            output.AppendLine($"- `{row.Name}` refused for {string.Join(", ", row.OriginalPreparation!.Unbound.Select(key => $"`{key}`"))}.");

        output.AppendLine();
        output.AppendLine("## Dependencies");
        output.AppendLine();
        output.AppendLine($"The original import tables contain {rows.Sum(row => row.Original.Imports.Length)} edges, with {inputs.Plan.ImportsOutsideExportTables.Length} distinct imported signatures absent from the reference export tables. " +
            $"The machine report orders {inputs.Plan.Order.Count} modules with registration gaps into {inputs.Plan.Groups.Count} dependency groups. " +
            "The following ranking measures the number of distinct original callers importing at least one unregistered signature. It omits dynamic calls and can include dormant paths.");
        output.AppendLine();
        output.AppendLine("| Missing dependency | Callers | Missing direct MFA | Prerequisite modules | Group |");
        output.AppendLine("| --- | ---: | ---: | ---: | ---: |");
        foreach (var row in rows.Where(row => row.MissingDirect > 0).OrderByDescending(row => row.CallersAwaitingRegistrations)
            .ThenBy(row => row.Name, StringComparer.Ordinal).Take(DependencyLeaders))
            output.AppendLine($"| {row.Name} | {row.CallersAwaitingRegistrations} | {row.MissingDirect} | {row.MissingImportedModules.Length} | {row.DependencyGroup} |");

        return output.ToString();
    }
}
