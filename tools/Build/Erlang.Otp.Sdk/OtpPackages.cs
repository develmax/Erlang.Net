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
            using var reader = new PEReader(File.OpenRead(path));
            MetadataReader metadata = reader.GetMetadataReader();
            if (metadata.GetString(metadata.GetAssemblyDefinition().Name) != Generated + name)
                throw new InvalidDataException(path);
            var type = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition)
                .Single(t => metadata.GetString(t.Namespace) == "Erlang.Generated"
                    && t.Attributes.HasFlag(TypeAttributes.Public));
            modules[name] = modules[name] with { ClrType = metadata.GetString(type.Name) };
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
                    Save(family + ".Managed", [Prefix + "Kernel.Managed"], []);
            }
            Save(family + ".Clr", ["Erlang.Net.Runtime.Clr"],
                group.Select(p => (paths[p.Key], "lib/net10.0/" + Generated + p.Key + ".dll")));
            Save(family, variants, []);
        }
        string bin = AppContext.BaseDirectory;
        Save(
            Prefix + "Sdk",
            [],
            new[] { "Sdk.props", "Sdk.targets" }.Select(s => (bin + s, "Sdk/" + s))
            .Append((catalog, "tools/catalog.json"))
            .Concat(new[] { "dll", "deps.json", "runtimeconfig.json" }
                .Select(ext => (bin + Prefix + "Sdk." + ext, "tools/" + Prefix + "Sdk." + ext))),
            true
        );

        void Save(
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
            var manifest = new XElement("package", metadata, new XElement("files"));
            using var input = new MemoryStream();
            manifest.Save(input);
            input.Position = 0;
            var builder = new PackageBuilder(input, null!);
            foreach (var (source, target) in assets.Append((Path.Combine(root, "docs/OTP-PORTS.md"), "licenses/OTP-PORTS.md"))
                .Concat(Directory.GetFiles(Path.Combine(root, "licenses"), "*.txt")
                    .Where(f => Path.GetFileName(f) != "LICENSE.local.txt").Select(f => (f, "licenses/" + Path.GetFileName(f)))))
                builder.Files.Add(new PhysicalPackageFile { SourcePath = Path.GetFullPath(source), TargetPath = target });
            using var output = File.Create(Path.Combine(feed, id + "." + Version + ".nupkg"));
            builder.Save(output);
        }
    }
}
