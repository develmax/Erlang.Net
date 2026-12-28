using Erlang;
using System.Security.Cryptography;
using System.Text.Json;
using static DirectCheckNames;
using static LanguageCheckNames;

internal static class LanguageSelection
{
    private static IEnumerable<RuntimeModuleSelection> Dependencies()
    {
        yield return RuntimeModuleSelection.Managed(ErlangModule);
        yield return RuntimeModuleSelection.Managed(FileApi, [ErlangModule, Server]);
        yield return RuntimeModuleSelection.Managed(Server, [ErlangModule, Gen]);
        yield return RuntimeModuleSelection.Managed(Gen, [ErlangModule]);
        yield return RuntimeModuleSelection.Managed(Application, [ErlangModule]);
        yield return RuntimeModuleSelection.Managed(Terms);
        yield return RuntimeModuleSelection.Managed(
            Os,
            [Application, Binary, ErlangModule, FileApi, Filename, Lists, Terms, TextModule, Unicode]
        );
        yield return RuntimeModuleSelection.ManagedInitArguments();
        yield return RuntimeModuleSelection.Managed(Binary);
        yield return RuntimeModuleSelection.Managed(Lists);
        yield return RuntimeModuleSelection.Managed(Utility);
        yield return RuntimeModuleSelection.Managed(Unicode, [Lists, Utility]);
        yield return RuntimeModuleSelection.Managed(TextModule, [Lists, Utility, Unicode]);
        yield return RuntimeModuleSelection.Managed(
            Filename,
            [Binary, ErlangModule, FileApi, Init, Lists, Os, TextModule, Unicode]
        );
        yield return RuntimeModuleSelection.Managed(Anno);
        yield return RuntimeModuleSelection.Managed(Proplists);
        yield return RuntimeModuleSelection.Managed(Maps);
        yield return RuntimeModuleSelection.Managed(Records);
        yield return RuntimeModuleSelection.Managed(MathApi);
    }

    internal static RuntimeLibrarySelection Strict(bool vocabulary = false) => new(
    [
        .. Dependencies(),
        RuntimeModuleSelection.ManagedIoLibFormatWriter(),
        RuntimeModuleSelection.ManagedIoLibWriter(),
        vocabulary ? RuntimeModuleSelection.ManagedErlScanKeywords() : RuntimeModuleSelection.ManagedErlScanMetadata(),
        RuntimeModuleSelection.ManagedErlFeatures(),
        RuntimeModuleSelection.ManagedEppSource()
    ]);

    internal static RuntimeLibrarySelection Linked(string root, IDictionary<string, string> images)
    {
        var bytes = File.ReadAllBytes(Path.Combine(root, Manifest));
        if (Convert.ToHexString(SHA256.HashData(bytes)) != PlanDigest)
            throw new InvalidDataException(Invalid);
        using var plan = JsonDocument.Parse(bytes);
        var modules = plan.RootElement.GetProperty(Modules).EnumerateArray()
            .Concat(plan.RootElement.GetProperty(Helpers).EnumerateArray()).ToArray();
        var selected = Dependencies().ToList();
        var names = modules.Select(entry => entry.GetProperty(ModuleField).GetString()!).ToArray();
        if (names is not [Features, Scan, Writer, Epp, Io, Format, Pretty])
            throw new InvalidDataException(Invalid);
        var resolved = selected.Select(item => item.Module).Concat(names).ToHashSet(StringComparer.Ordinal);
        foreach (var module in modules)
        {
            var name = module.GetProperty(ModuleField).GetString()!;
            var path = module.GetProperty(ImageField).GetString()!;
            if (!path.StartsWith(ApplicationPath, StringComparison.Ordinal)
                || path.Contains('\\') || path.Split('/').Any(item => item is "" or "." or ".."))
                throw new InvalidDataException(ImagePath);
            var input = File.ReadAllBytes(Path.Combine(root, path));
            var digest = Convert.ToHexString(SHA256.HashData(input));
            if (digest != module.GetProperty(HashField).GetString())
                throw new InvalidDataException(Invalid);
            images.Add(name, digest);
            var imports = module.GetProperty(ImportField).EnumerateArray()
                .Select(value => value.GetString()!.Split(':')[0])
                .Where(resolved.Contains).Distinct(StringComparer.Ordinal);
            selected.Add(RuntimeModuleSelection.BeamWithRegistryImports(name, input, imports));
        }

        return new RuntimeLibrarySelection(selected);
    }

    internal static int Rejections()
    {
        int rejected = 0;

        void Reject(Action action)
        {
            try
            {
                action();
            }
            catch (ArgumentException)
            {
                rejected++;

                return;
            }

            throw new InvalidDataException(Invalid);
        }

        var features = RuntimeModuleSelection.ManagedErlFeatures();
        foreach (var selection in new[] { features, RuntimeModuleSelection.ManagedEppSource(), RuntimeModuleSelection.ManagedErlScanKeywords() })
            foreach (var missing in selection.Dependencies)
                Reject(() => RuntimeModuleSelection.Managed(selection.Module, selection.Dependencies.Where(x => x != missing)));
        Reject(() => RuntimeModuleSelection.Managed(Features, [.. features.Dependencies, Code]));
        Reject(() => RuntimeModuleSelection.Managed(Features, [.. features.Dependencies, BeamLib]));
        var full = Strict();

        void Replace(RuntimeModuleSelection item)
            => Reject(() => new RuntimeLibrarySelection(full.Modules.Select(x => x.Module == item.Module ? item : x)));
        Replace(RuntimeModuleSelection.Managed(Init, [ErlangModule]));
        Replace(RuntimeModuleSelection.ManagedIoLibScan());
        Replace(RuntimeModuleSelection.ManagedIoLibText());
        Replace(RuntimeModuleSelection.ManagedIoLibFormatScan());
        Replace(RuntimeModuleSelection.ManagedIoLibFormatText());
        Replace(RuntimeModuleSelection.ManagedErlFeaturesWithInspection());
        foreach (var missing in RuntimeModuleSelection.ManagedIoLibWriter().Dependencies)
            Reject(() => new RuntimeLibrarySelection(full.Modules.Where(choice => choice.Module != missing)));

        return rejected;
    }
}
