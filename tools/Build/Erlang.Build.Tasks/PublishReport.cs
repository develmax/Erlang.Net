using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;

public static partial class PublishReport
{
    private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;

    private sealed record Module(
        string Name,
        string Kind,
        string Selected,
        string Reason,
        string[] Providers,
        string[] Dependencies
    );
    private sealed record Node(
        string Id,
        string Version,
        string Kind,
        string[] Dependencies
    )
    {
        public SortedSet<string> Reasons { get; } = new(StringComparer.Ordinal);
        public SortedSet<string> Files { get; } = new(StringComparer.Ordinal);
        public SortedSet<string> Parents { get; } = new(Ids);
    }

    private sealed record Engine(string Name, bool Published, string[] Paths);
    private sealed record Image(
        string Name,
        string Backend,
        string Preferred,
        string File
    );

    public static int Run(string request)
    {
        try
        {
            ReadRequest(request);

            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Erlang SDK : error ERLRPT001: " + error.Message);

            return 1;
        }
    }

    internal static void ReadRequest(string request) =>
        Generate(File.ReadAllLines(request).Select(line => line.Split('|')).ToArray());

    private static void Generate(string[][] input)
    {
        IEnumerable<string[]> Rows(string key) => input.Where(r => r[0] == key);
        var app = Rows("App").Single();
        string directory = Rows("Destination").Single()[1];
        var files = Rows("File").OrderBy(r => r[1], StringComparer.Ordinal).ToArray();
        var direct = Rows("Direct").ToLookup(r => r[1], r => r[2], Ids);
        var variants = Rows("Variant").Select(r => r[1]).ToHashSet(Ids);
        var pins = Rows("Pin").ToDictionary(r => r[1], r => r[2], StringComparer.Ordinal);
        var defaults = Rows("Default").Select(r => r[1]).ToHashSet(StringComparer.Ordinal);
        var modules = new List<Module>();
        var unknown = new List<string>();
        using var assets = JsonDocument.Parse(File.ReadAllBytes(Rows("Assets").Single()[1]));
        var targets = assets.RootElement.GetProperty("targets");
        if (!targets.TryGetProperty(app[2] + "/" + app[3], out var graph))
            graph = targets.GetProperty(app[2]);
        var projects = new Dictionary<string, string>(OperatingSystem.IsWindows() ? Ids : StringComparer.Ordinal);
        var nodes = new SortedDictionary<string, Node>(Ids);
        foreach (var entry in graph.EnumerateObject())
        {
            var key = entry.Name.Split('/');
            if (entry.Value.GetProperty("type").GetString() == "project")
            {
                var root = assets.RootElement;
                string host = root.GetProperty("project").GetProperty("restore").GetProperty("projectPath").GetString()!;
                string relative = root.GetProperty("libraries").GetProperty(entry.Name).GetProperty("msbuildProject").GetString()!;
                string project = Path.GetFullPath(relative, Path.GetDirectoryName(host)!);
                foreach (var local in Rows("Project"))
                    if (local[2].Length != 0 && projects.Comparer.Equals(project, Path.GetFullPath(local[2])))
                        projects[local[1]] = key[0];
            }
            var edges = entry.Value.TryGetProperty("dependencies", out var deps)
                ? deps.EnumerateObject().Select(p => p.Name).Order(Ids).ToArray() : [];
            nodes.Add(key[0], new(
                key[0],
                key[1],
                entry.Value.GetProperty("type").GetString()!,
                edges
            ));
        }
        foreach (var node in nodes.Values)
        {
            foreach (string child in node.Dependencies)
                if (nodes.TryGetValue(child, out var dependency))
                    dependency.Parents.Add(node.Id);
            foreach (string marker in direct[node.Id])
                node.Reasons.Add(marker == "true" ? "Application source backend" : "PackageReference");
            if (variants.Contains(node.Id))
                node.Reasons.Add("Split catalog " + node.Id[..node.Id.LastIndexOf('.')]);
        }

        foreach (var row in Rows("Otp"))
        {
            using var plan = JsonDocument.Parse(File.ReadAllBytes(row[1]));
            foreach (var item in plan.RootElement.EnumerateObject())
            {
                var choice = item.Value;
                string package = choice.GetProperty("Package").GetString()!;
                string source = choice.GetProperty("RequestedBy").GetString()!;
                modules.Add(new(
                    item.Name,
                    "OTP",
                    choice.GetProperty("Backend").GetString()!,
                    source,
                    [package],
                    choice.GetProperty("Dependencies").Deserialize<string[]>()!
                ));
                if (nodes.TryGetValue(package, out var node))
                    node.Reasons.Add($"OTP {item.Name} requested by {source}");
            }
        }
        if (modules.Count > 0 && modules.All(m => m.Selected == "Managed")
            && nodes.TryGetValue("Erlang.Otp.Kernel.Managed", out var kernel))
            kernel.Reasons.Add("Managed OTP bootstrap");
        var images = new List<Image>();
        foreach (var file in files)
        {
            string name = file[1].Replace('\\', '/');
            string owner = file[2].Length == 0 ? projects.GetValueOrDefault(file[3], "") : file[2];
            if (nodes.TryGetValue(owner, out var node))
                node.Files.Add(name);
            if (name.EndsWith(".beam", StringComparison.OrdinalIgnoreCase))
                modules.Add(new(
                    Path.GetFileNameWithoutExtension(name),
                    "ERTS",
                    "Beam",
                    "OTP export",
                    [name],
                    []
                ));
            if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && !name.Contains('/') && File.Exists(file[3]))
                Inspect(
                    file[3],
                    name,
                    images,
                    unknown
                );
        }
        foreach (var group in images.GroupBy(i => i.Name))
        {
            string name = group.Key;
            var available = group.SelectMany(i => i.Backend == "Both" ? new[] { "Beam", "Clr" } : [i.Backend]).Distinct().ToArray();
            bool pinned = pins.TryGetValue(name, out string? pin);
            string selected = pin ?? (available.Length == 1 ? available[0] : group.Last().Preferred);
            string reason = pinned ? (defaults.Contains(name) ? "ErlangLibraryBackend" : "ErlangModuleOverride")
                : available.Length == 1 ? "Only implementation" : "Default (launch option can change it)";
            if (selected == "Unknown")
                reason = "Legacy catalog without default metadata";
            else if (!available.Contains(selected))
                reason = "Unavailable override";
            if (app[4] == "")
            {
                selected = "Host";
                reason = "Registration controlled by C#";
            }
            modules.Add(new(
                name,
                "User",
                selected,
                reason,
                group.Select(i => i.File + " (" + i.Backend + ")").ToArray(),
                []
            ));
            foreach (var image in group)
            {
                string id = Path.GetFileNameWithoutExtension(image.File);
                if (nodes.TryGetValue(id, out var node) && variants.Contains(id))
                    node.Reasons.Add(name + (image.Backend == selected ? " selected" : " available") + " / " + image.Backend);
            }
        }
        foreach (var node in nodes.Values)
        {
            if (node.Parents.Count == 0 && node.Reasons.Count == 0)
                node.Reasons.Add(node.Kind == "project" ? "ProjectReference" : "Restore root");
        }
        var engines = new[] { "Clr", "Beam" }.Select(backend =>
        {
            string file = "Erlang.Runtime." + backend + ".dll";
            bool present = files.Any(f => Ids.Equals(f[1], file));

            return new Engine(backend, present, Paths(nodes, "Erlang.Net.Runtime." + backend));
        }).ToArray();
        var ordered = modules.OrderBy(m => m.Kind, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal).ToArray();
        var optimization = Analyze(
            app,
            Rows("Delivery").Single(),
            nodes,
            variants,
            ordered,
            images,
            engines,
            unknown,
            files
        );
        var report = new
        {
            Schema = 1,
            Optimization = optimization,
            Application = app[1],
            Framework = app[2],
            RuntimeIdentifier = app[3],
            Host = app[4] == "" ? "C#" : app[4],
            LibraryPolicy = app[5],
            Engines = engines,
            Modules = ordered,
            Packages = nodes.Values,
            UninspectedCatalogs = unknown,
            Files = files.Select(f => f[1].Replace('\\', '/'))
        };
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        WriteMarkdown(
            directory,
            app[1],
            engines,
            ordered,
            nodes.Values,
            optimization,
            unknown
        );
    }

    private static string[] Paths(SortedDictionary<string, Node> nodes, string engine)
    {
        if (!nodes.ContainsKey(engine))
            return [];
        var paths = new List<string>();
        var queue = new Queue<(string Id, string Path)>();
        var seen = new HashSet<string>(Ids);
        queue.Enqueue((engine, engine));
        while (queue.TryDequeue(out var next))
        {
            if (!seen.Add(next.Id))
                continue;
            Node node = nodes[next.Id];
            if (node.Reasons.Count != 0)
                paths.Add(next.Path);
            foreach (var parent in node.Parents)
                queue.Enqueue((parent, parent + " -> " + next.Path));
        }

        return paths.ToArray();
    }

    private static void Inspect(
        string path,
        string file,
        List<Image> images,
        List<string> unknown
    )
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata)
                return;
            var reader = pe.GetMetadataReader();
            foreach (var handle in reader.TypeDefinitions)
            {
                var type = reader.GetTypeDefinition(handle);
                if (!reader.StringComparer.Equals(type.Name, "SdkModuleCatalog")
                    || !reader.StringComparer.Equals(type.Namespace, "Erlang.Generated"))
                    continue;
                foreach (var fieldHandle in type.GetFields())
                {
                    var field = reader.GetFieldDefinition(fieldHandle);
                    if (!reader.StringComparer.Equals(field.Name, "InventoryV1"))
                        continue;
                    var value = reader.GetConstant(field.GetDefaultValue());
                    string text = Encoding.Unicode.GetString(reader.GetBlobBytes(value.Value));
                    foreach (string entry in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var parts = entry.Split(':');
                        if (parts.Length == 3)
                            images.Add(new(
                                parts[0],
                                parts[1],
                                parts[2],
                                file
                            ));
                    }

                    return;
                }
                // Earlier SDKs emitted the same catalog class, generated types
                // and embedded BEAM images without the preference constant.
                var clr = reader.TypeDefinitions.Select(reader.GetTypeDefinition)
                    .Select(t => reader.GetString(t.Name))
                    .Where(n => n.StartsWith("ErlangModule_", StringComparison.Ordinal))
                    .Select(n => n["ErlangModule_".Length..]).ToHashSet(StringComparer.Ordinal);
                var beam = reader.ManifestResources.Select(reader.GetManifestResource)
                    .Select(r => reader.GetString(r.Name))
                    .Where(n => n.StartsWith("erlang.", StringComparison.Ordinal) && n.EndsWith(".beam", StringComparison.Ordinal))
                    .Select(n => n["erlang.".Length..^".beam".Length]).ToHashSet(StringComparer.Ordinal);
                if (clr.Count + beam.Count == 0)
                    unknown.Add(file);
                foreach (string name in clr.Union(beam).Order(StringComparer.Ordinal))
                {
                    string mode = clr.Contains(name) ? beam.Contains(name) ? "Both" : "Clr" : "Beam";
                    images.Add(new(
                        name,
                        mode,
                        "Unknown",
                        file
                    ));
                }
            }
        }
        catch (BadImageFormatException)
        {
            // Native libraries can also have a DLL extension.
        }
    }

    private static void WriteMarkdown(
        string directory,
        string app,
        Engine[] engines,
        Module[] modules,
        IEnumerable<Node> packages,
        Analysis optimization,
        List<string> unknown
    )
    {
        string Escape(string value) => System.Net.WebUtility.HtmlEncode(value).Replace("|", "&#124;").Replace("\n", " ").Replace("\r", " ");

        string Join(IEnumerable<string> values) => Escape(string.Join(", ", values));
        var text = new StringBuilder("# Erlang publish report for " + Escape(app) + "\n\n");
        WriteOptimization(text, optimization);
        text.AppendLine("## Execution engines").AppendLine();
        foreach (var engine in engines)
        {
            text.AppendLine($"### {engine.Name} ({(engine.Published ? "published" : "absent")})").AppendLine();
            foreach (string path in engine.Paths)
                text.AppendLine("- " + Escape(path));
            text.AppendLine();
        }
        text.AppendLine("## Modules at startup").AppendLine();
        foreach (string file in unknown)
            text.AppendLine("Missing module inventory in " + Escape(file)).AppendLine();
        text.AppendLine("| Module | Kind | Backend | Reason | Providers | Dependencies |");
        text.AppendLine("| --- | --- | --- | --- | --- | --- |");
        foreach (var m in modules)
            text.AppendLine($"| {Escape(m.Name)} | {m.Kind} | {Escape(m.Selected)} | {Escape(m.Reason)} | {Join(m.Providers)} | {Join(m.Dependencies)} |");
        text.AppendLine().AppendLine("## Restored packages and projects").AppendLine();
        text.AppendLine("| Dependency | Version | Kind | Required by | Reason | Published files |");
        text.AppendLine("| --- | --- | --- | --- | --- | --- |");
        foreach (var node in packages)
            text.AppendLine($"| {Escape(node.Id)} | {Escape(node.Version)} | {node.Kind} | {Join(node.Parents)} | {Join(node.Reasons)} | {node.Files.Count} |");
        File.WriteAllText(Path.Combine(directory, "report.md"), text.ToString());
    }
}
