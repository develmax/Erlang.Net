using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Xml.Linq;
using NuGet.Packaging;

internal static class OtpPackages
{
    private const string Version = "0.1.0";
    private const string Prefix = "Erlang.Otp.";
    private const string Generated = Prefix + "Generated.";

    internal static void Pack(
        string root,
        string report,
        string feed,
        string otp
    )
    {
        root = Path.GetFullPath(root);
        Directory.CreateDirectory(feed);
        string catalog = report + ".catalog.json";
        string versionFile = Path.Combine(otp, "releases/29/OTP_VERSION");
        if (File.ReadAllText(versionFile).Trim() != "29.2.1")
            throw new InvalidDataException(versionFile);
        using var corpus = JsonDocument.Parse(File.ReadAllText(report));
        var oracle = corpus.RootElement.GetProperty("Modules").EnumerateArray()
            .Where(row => row.GetProperty("Status").GetString() == "Built")
            .Select(row => row.GetProperty("Beam").GetString()!)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path)!, path => Path.Combine(otp, path));
        OtpCatalog.Index(root, catalog, oracle);
        var modules = JsonSerializer.Deserialize<Dictionary<string, OtpModule>>(File.ReadAllText(catalog))!;
        var paths = Directory.EnumerateFiles(report + ".assemblies", "*.dll", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path)!);
        foreach (var name in modules.Keys.ToArray())
        {
            string path = paths[name];
            using var stream = File.OpenRead(path);
            modules[name] = modules[name] with { ClrType = ReadType(name, stream) };
        }
        File.WriteAllText(catalog, JsonSerializer.Serialize(modules));
        foreach (var group in modules.GroupBy(p => p.Value.App))
        {
            string family = Prefix + group.Key;
            var variants = new List<string> { family + ".Beam", family + ".Clr" };
            if (group.Any(p => p.Value.Managed != null))
            {
                variants.Add(family + ".Managed");
                if (group.Key is not ("Stdlib" or "Kernel"))
                    Save(
                        root,
                        feed,
                        family + ".Managed",
                        [Prefix + "Kernel.Managed"],
                        []
                    );
            }
            Save(
                root,
                feed,
                family + ".Clr",
                ["Erlang.Net.Runtime.Clr"],
                group.Select(p => (paths[p.Key], "lib/net10.0/" + Generated + p.Key + ".dll"))
            );
            Save(
                root,
                feed,
                family,
                variants,
                []
            );
        }
        SaveSdk(root, feed, catalog);
    }

    private static string ReadType(string name, Stream stream)
    {
        using var reader = new PEReader(stream);
        MetadataReader metadata = reader.GetMetadataReader();
        if (metadata.GetString(metadata.GetAssemblyDefinition().Name) != Generated + name)
            throw new InvalidDataException(name);
        var type = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition)
            .Single(t => metadata.GetString(t.Namespace) == "Erlang.Generated"
                && t.Attributes.HasFlag(TypeAttributes.Public));

        return metadata.GetString(type.Name);
    }

    // SDK-only rebuild for a trusted local feed from the same OTP baseline.
    internal static void PackSdk(string root, string feed)
    {
        string catalog = Path.GetTempFileName();
        try
        {
            OtpCatalog.Index(root, catalog);
            var modules = JsonSerializer.Deserialize<Dictionary<string, OtpModule>>(File.ReadAllText(catalog))!;
            foreach (var group in modules.GroupBy(p => p.Value.App).ToArray())
            {
                string package = Path.Combine(feed, $"{Prefix}{group.Key}.Clr.{Version}.nupkg");
                using var archive = System.IO.Compression.ZipFile.OpenRead(package);
                foreach (var (name, module) in group)
                {
                    string path = $"lib/net10.0/{Generated}{name}.dll";
                    using var input = (archive.GetEntry(path) ?? throw new InvalidDataException(path)).Open();
                    using var image = new MemoryStream();
                    input.CopyTo(image);
                    image.Position = 0;
                    modules[name] = module with { ClrType = ReadType(name, image) };
                }
            }
            File.WriteAllText(catalog, JsonSerializer.Serialize(modules));
            SaveSdk(root, feed, catalog);
        }
        finally
        {
            File.Delete(catalog);
        }
    }

    private static void SaveSdk(string root, string feed, string catalog)
    {
        string bin = AppContext.BaseDirectory;
        Save(
            root,
            feed,
            Prefix + "Sdk",
            [],
            new[] { "Sdk.props", "Sdk.targets", "Variants.targets", "Erlang.Build.Tasks.targets" }.Select(s => (bin + s, "Sdk/" + s))
            .Append((bin + "Erlang.Build.Tasks.dll", "tools/Erlang.Build.Tasks.dll"))
            .Append((catalog, "tools/catalog.json"))
            .Concat(new[] { "dll", "deps.json", "runtimeconfig.json" }
                .Select(ext => (bin + Prefix + "Sdk." + ext, "tools/" + Prefix + "Sdk." + ext))),
            true
        );

    }

    private static void Save(
        string root,
        string feed,
        string id,
        IEnumerable<string> dependencies,
        IEnumerable<(string Source, string Target)> assets,
        bool sdk = false
    )
    {
        var metadata = new XElement(
            "metadata",
            new XElement("id", id),
            new XElement("version", Version),
            new XElement("authors", "Erlang.Net"),
            new XElement("description", id + " for Erlang/OTP 29.2.1"),
            new XElement("license", new XAttribute("type", "expression"), "Apache-2.0"),
            sdk ? new XElement("packageTypes", new XElement("packageType", new XAttribute("name", "MSBuildSdk"))) : null,
            new XElement(
                "dependencies",
                new XElement(
                    "group",
                    new XAttribute("targetFramework", "net10.0"),
                    dependencies.Select(d => new XElement("dependency", new XAttribute("id", d), new XAttribute("version", "[" + Version + "]")))
                )
            )
        );
        var files = assets.ToArray();
        var symbols = files.Where(file => file.Target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .Select(file => (Source: Path.ChangeExtension(file.Source, ".pdb"), Target: Path.ChangeExtension(file.Target, ".pdb")))
            .ToArray();
        foreach (var symbol in symbols)
            if (!File.Exists(symbol.Source))
                throw new FileNotFoundException("Rebuild the OTP package inputs with Portable PDBs.", symbol.Source);

        string path = Path.Combine(feed, id + "." + Version);
        WritePackage(
            path + ".nupkg",
            metadata,
            files.Append((Path.Combine(root, "docs/OTP-PORTS.md"), "licenses/OTP-PORTS.md"))
                .Concat(Directory.GetFiles(Path.Combine(root, "licenses"), "*.txt")
                    .Where(f => Path.GetFileName(f) != "LICENSE.local.txt").Select(f => (f, "licenses/" + Path.GetFileName(f))))
        );
        if (symbols.Length == 0)
            return;

        metadata.Element("dependencies")?.Remove();
        metadata.Element("packageTypes")?.Remove();
        metadata.Add(new XElement("packageTypes", new XElement("packageType", new XAttribute("name", "SymbolsPackage"))));
        WritePackage(path + ".snupkg", metadata, symbols);
    }

    private static void WritePackage(
        string path,
        XElement metadata,
        IEnumerable<(string Source, string Target)> files
    )
    {
        var manifest = new XElement("package", metadata, new XElement("files"));
        using var input = new MemoryStream();
        manifest.Save(input);
        input.Position = 0;
        var builder = new PackageBuilder(input, null!);
        foreach (var (source, target) in files)
            builder.Files.Add(new PhysicalPackageFile { SourcePath = Path.GetFullPath(source), TargetPath = target });
        using var output = File.Create(path);
        builder.Save(output);
    }
}
