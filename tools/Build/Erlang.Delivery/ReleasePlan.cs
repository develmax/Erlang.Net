using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

internal static class ReleasePlan
{
    private static readonly string[] Core = [
        "Erlang.Analysis",
        "Erlang.Build.Tasks",
        "Erlang.Net.Beam.Format",
        "Erlang.Net.CSharp",
        "Erlang.Net.Compiler",
        "Erlang.Net.Hybrid",
        "Erlang.Net.Runtime",
        "Erlang.Net.Runtime.Beam",
        "Erlang.Net.Runtime.Clr",
        "Erlang.Net.Runtime.Core",
        "Erlang.Net.Sdk",
        "Erlang.Net.Serialization",
        "Erlang.Net.Templates",
        "Erlang.Net.Terms",
        "Erlang.Net.Tool",
        "Erlang.Otp.Behaviours",
        "Erlang.Otp.Kernel.Managed",
        "Erlang.Otp.Stdlib.Managed",
    ];

    internal static string Publisher()
    {
        var id = Environment.GetEnvironmentVariable("MARKETPLACE_PUBLISHER");
        if (string.IsNullOrEmpty(id))
            return "erlang-net";
        if (!Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9_-]*\z"))
            throw new InvalidDataException(DeliveryErrors.Extension);

        return id;
    }

    internal static string VersionOf(string tag)
    {
        if (!Regex.IsMatch(tag, @"\Av(0|[1-9][0-9]{0,4})(\.(0|[1-9][0-9]{0,4})){2}\z") ||
            tag[1..].Split('.').Any(x => int.Parse(x) > ushort.MaxValue - 1))
            throw new ArgumentException(DeliveryErrors.Version);

        return tag[1..];
    }

    internal static void Create(string root, string version)
    {
        var packages = Inventory(root, version);
        File.WriteAllText(Path.Combine(root, "packages.json"), JsonSerializer.Serialize(packages));
        File.WriteAllLines(Path.Combine(root, "publish-order.txt"), Order(packages));
    }

    internal static string[] Verify(string root, string version)
    {
        if (!Checksums(root).SequenceEqual(File.ReadAllLines(Path.Combine(root, "SHA256SUMS"))))
            throw new InvalidDataException(DeliveryErrors.Integrity);
        var packages = Inventory(root, version);
        var order = Order(packages);
        if (!order.SequenceEqual(File.ReadAllLines(Path.Combine(root, "publish-order.txt"))) ||
            JsonSerializer.Serialize(packages) != File.ReadAllText(Path.Combine(root, "packages.json")))
            throw new InvalidDataException(DeliveryErrors.Integrity);

        return order;
    }

    internal static string[] Select(string[] order, string? id)
    {
        if (string.IsNullOrEmpty(id))
            return order;
        string? match = order.SingleOrDefault(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (match == null)
            throw new InvalidDataException(DeliveryErrors.Package + ": " + id);

        return [match];
    }

    internal static string[] Order(Dictionary<string, Dictionary<string, string>> packages)
    {
        var pending = packages.Keys.ToHashSet();
        var ordered = new List<string>();
        while (pending.Count > 0)
        {
            var next = pending.Order(StringComparer.Ordinal).FirstOrDefault(name =>
                packages[name].Keys.Where(d => d.StartsWith("Erlang.", StringComparison.OrdinalIgnoreCase)).All(ordered.Contains));
            if (next == null)
                throw new InvalidDataException(DeliveryErrors.Dependency);
            ordered.Add(next);
            pending.Remove(next);
        }

        return ordered.ToArray();
    }

    private static Dictionary<string, Dictionary<string, string>> Inventory(string root, string version)
    {
        var feed = Path.Combine(root, "nuget");
        var expected = Core.Concat(Directory.GetFiles("src/Otp/Original", "*.csproj", SearchOption.AllDirectories)
            .Select(p => Path.GetFileNameWithoutExtension(p))).Order(StringComparer.Ordinal).ToArray();
        var packages = new Dictionary<string, Dictionary<string, string>>();
        var expectedFiles = new HashSet<string>();
        foreach (string name in expected)
        {
            string stem = $"{name}.{version}";
            string path = Path.Combine(feed, stem + ".nupkg");
            expectedFiles.Add(Path.GetFileName(path));
            using var zip = ZipFile.OpenRead(path);
            FrameworkFeed.Verify(zip, name);
            var spec = zip.Entries.Single(x => x.FullName.EndsWith(".nuspec"));
            using var stream = spec.Open();
            var meta = XElement.Load(stream).Elements().Single(x => x.Name.LocalName == "metadata");

            string Field(string key) => meta.Elements().Single(x => x.Name.LocalName == key).Value;
            if (Field("id") != name || Field("version") != version)
                throw new InvalidDataException(DeliveryErrors.Package + ": " + path);
            VerifyIcon(zip, Field("icon"), "erlang-net.png");
            var deps = new Dictionary<string, string>();
            foreach (var node in meta.Descendants().Where(x => x.Name.LocalName == "dependency"))
            {
                string id = node.Attribute("id")!.Value;
                string range = node.Attribute("version")!.Value;
                if (id.StartsWith("Erlang.") && range.Split(',')[0].Trim('[', ']', ' ') != version)
                    throw new InvalidDataException(DeliveryErrors.Dependency + ": " + id);
                deps[id] = range;
            }
            packages.Add(name, deps);
            if (name is "Erlang.Net.Hybrid" or "Erlang.Net.Templates")
                continue;
            expectedFiles.Add(stem + ".snupkg");
            using var symbols = ZipFile.OpenRead(Path.Combine(feed, stem + ".snupkg"));
            FrameworkFeed.Verify(symbols, name);
            if (!symbols.Entries.Any(x => x.FullName.EndsWith(".pdb")))
                throw new InvalidDataException(DeliveryErrors.Package + ": " + stem);
        }
        if (!expectedFiles.SetEquals(Directory.GetFiles(feed).Select(p => Path.GetFileName(p))))
            throw new InvalidDataException(DeliveryErrors.Package);
        CheckExtension(Path.Combine(root, $"Erlang.Net.VSCode-{version}.vsix"), version, true);
        CheckExtension(Path.Combine(root, $"Erlang.Net.VisualStudio-{version}.vsix"), version, false);

        return packages;
    }

    internal static void CheckExtension(string path, string version, bool code)
    {
        using var zip = ZipFile.OpenRead(path);

        Stream Read(string key) => zip.GetEntry(key)?.Open() ?? throw new InvalidDataException(DeliveryErrors.Extension + ": " + key);
        using var manifest = Read("extension.vsixmanifest");
        var document = XElement.Load(manifest);
        var identity = document.Descendants().Single(x => x.Name.LocalName == "Identity");
        var publisher = identity.Attribute("Publisher")!.Value;
        if (identity.Attribute("Version")!.Value != version || publisher != (code ? Publisher() : "Erlang.Net"))
            throw new InvalidDataException(DeliveryErrors.Extension);
        string icon = code ? "extension/erlang-net.png" : "erlang-net.png";
        VerifyIcon(zip, document.Descendants().Single(x => x.Name.LocalName == "Icon").Value, icon);
        if (!document.Descendants().Any(x => (string?)x.Attribute("Type") == "Microsoft.VisualStudio.Services.Icons.Default" && (string?)x.Attribute("Path") == icon))
            throw new InvalidDataException(DeliveryErrors.Extension);
        using var server = Read((code ? "extension/" : "") + "server/Erlang.LanguageServer.dll");
        if (code)
        {
            if (!document.Descendants().Any(x => x.Name.LocalName == "GalleryFlags" && x.Value.Split(' ').Contains("Public")))
                throw new InvalidDataException(DeliveryErrors.Extension);
            using var data = Read("extension/package.json");
            using var json = JsonDocument.Parse(data);
            var meta = json.RootElement;
            if (meta.GetProperty("icon").GetString() != "erlang-net.png" ||
                meta.GetProperty("version").GetString() != version || meta.GetProperty("publisher").GetString() != publisher ||
                meta.GetProperty("name").GetString() != identity.Attribute("Id")!.Value)
                throw new InvalidDataException(DeliveryErrors.Extension);
        }
        else
        {
            using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, "marketplace.json")));
            if (config.RootElement.GetProperty("publisher").GetString() != Publisher())
                throw new InvalidDataException(DeliveryErrors.Extension);
            var architectures = document.Descendants().Where(x => x.Name.LocalName == "ProductArchitecture").Select(x => x.Value);
            if (!architectures.ToHashSet().SetEquals(["amd64", "arm64"]))
                throw new InvalidDataException(DeliveryErrors.Extension);
            using var library = Read("Erlang.Net.VisualStudio.dll");
            using var installer = Read("manifest.json");
            using var metadata = JsonDocument.Parse(installer);
            using var catalog = Read("catalog.json");
            using var index = JsonDocument.Parse(catalog);
            if (metadata.RootElement.GetProperty("version").GetString() != version ||
                metadata.RootElement.GetProperty("id").GetString() != identity.Attribute("Id")!.Value ||
                !index.RootElement.GetProperty("packages").EnumerateArray().Any(package =>
                    package.GetProperty("id").GetString() == identity.Attribute("Id")!.Value &&
                    package.GetProperty("version").GetString() == version))
                throw new InvalidDataException(DeliveryErrors.Extension);
            foreach (string kind in new[] { "console", "lib", "test" })
                Read($"ProjectTemplates/Erlang/{kind}/{kind}.vstemplate").Dispose();
        }
    }

    private static void VerifyIcon(ZipArchive zip, string actual, string expected)
    {
        if (actual != expected || zip.GetEntry(expected) is not { } entry)
            throw new InvalidDataException(DeliveryErrors.MissingIcon + expected);
        using var stream = entry.Open();
        using var source = File.OpenRead("docs/brand/erlang-net.png");
        if (!SHA256.HashData(stream).SequenceEqual(SHA256.HashData(source)))
            throw new InvalidDataException(DeliveryErrors.UnexpectedIcon + expected);
    }

    internal static void WriteChecksums(string root) =>
        File.WriteAllText(Path.Combine(root, "SHA256SUMS"), string.Join('\n', Checksums(root)) + "\n");

    private static IEnumerable<string> Checksums(string root)
    {
        foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (relative == "SHA256SUMS")
                continue;
            using var stream = File.OpenRead(path);
            yield return $"{Convert.ToHexStringLower(SHA256.HashData(stream))}  {relative}";
        }
    }
}
