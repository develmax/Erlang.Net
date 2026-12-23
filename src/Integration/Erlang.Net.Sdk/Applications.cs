using System.Text.Json;
using Erlang;
using Erlang.Compiler;
using static ApplicationTerms;

internal sealed record Requirement(
    string Name,
    string Version,
    bool External,
    bool Optional
);
internal sealed record ApplicationIndex(
    string Name,
    string Version,
    string[] Modules,
    string[] Files,
    Requirement[] Dependencies
)
{
    public string DirectoryName => "lib/" + Name + "-" + Version;
}

internal sealed record ApplicationFile(
    string Path,
    string RelativePath,
    string Scope,
    string Package = ""
);

internal sealed class Applications
{
    private readonly string output;
    private readonly Dictionary<string, ApplicationIndex> apps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> owners = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> modulePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ApplicationFile>> resources = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> direct = new(StringComparer.Ordinal);
    private readonly List<ApplicationFile> files = [];
    private readonly List<string> roots = [];
    private readonly string[][] rows;
    private readonly bool executable;

    internal Applications(string[][] rows, string output, bool executable)
    {
        this.output = output;
        this.rows = rows;
        this.executable = executable;
        var settings = Rows("Application").Single();
        var directProjects = Rows("Local").Select(r => Path.GetFullPath(r[1])).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var local in Rows("Project"))
        {
            string index = local[1] + ".erlang-app.json";
            if (File.Exists(index))
                Import(
                    index,
                    local[1],
                    "",
                    local[2] != "" && directProjects.Contains(Path.GetFullPath(local[2]))
                );
        }
        if (Rows("Reference").Any())
            Packages(settings[4], settings[5]);
        string[] sources = Rows("Descriptor").Select(r => r[1]).ToArray();
        if (sources.Length > 1)
            throw Invalid("expected one .app.src per project");
        string name = settings[1];
        if (sources.Length == 1 && name == "")
            name = Path.GetFileName(sources[0])[..^".app.src".Length];
        if (name != "")
            Create(
                Name(name),
                sources.SingleOrDefault() ?? "",
                settings[2],
                settings[3]
            );
        else if (Rows("Dependency").Any() || sources.Length > 0)
            throw Invalid("set ErlangApplicationName or provide src/<name>.app.src");
        if (executable && settings[6] != "" && bool.Parse(settings[6]))
            AutoStart = name != "" ? name : throw Invalid("ErlangStartApplication requires an application name");

        Finish();
    }

    private IEnumerable<string[]> Rows(string key) => rows.Where(r => r[0] == key);

    internal string? LibraryPath => roots.Count == 0 ? null : string.Join(Path.PathSeparator, roots.Distinct());

    private void Packages(string path, string framework)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = document.RootElement;
        var folders = root.GetProperty("packageFolders").EnumerateObject().Select(p => p.Name).ToArray();
        string index = $"erlang/{framework}/application.v1.json";
        var declared = Rows("Package").Select(r => r[1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var target in root.GetProperty("targets").GetProperty(framework).EnumerateObject())
        {
            var library = root.GetProperty("libraries").GetProperty(target.Name);
            if (!library.TryGetProperty("files", out var entries)
                || !entries.EnumerateArray().Any(f => f.GetString() == index))
                continue;
            string relative = library.GetProperty("path").GetString()!;
            string file = folders.Select(folder => Path.Combine(folder, relative, index)).First(File.Exists);
            string id = target.Name.Split('/')[0];
            bool split = id.EndsWith(".Beam", StringComparison.OrdinalIgnoreCase) || id.EndsWith(".Clr", StringComparison.OrdinalIgnoreCase);
            string family = split ? id[..id.LastIndexOf('.')] : id;
            Import(
                file,
                family + "/" + target.Name.Split('/')[1],
                id,
                declared.Contains(id) || declared.Contains(family)
            );
        }
    }

    private void Import(
        string file,
        string owner,
        string package,
        bool isDirect
    )
    {
        var app = JsonSerializer.Deserialize<ApplicationIndex>(File.ReadAllBytes(file));
        if (app == null)
            return;
        Name(app.Name);
        Version(app.Version);
        if (isDirect)
            direct.Add(app.Name);
        string root = Path.GetDirectoryName(file)!;
        var imported = new List<ApplicationFile>();
        foreach (string item in app.Files)
        {
            string relative = app.DirectoryName + "/" + Safe(item);
            string source = Path.Combine(root, relative);
            if (!File.Exists(source))
                throw Invalid("missing resource " + item + " in " + owner);
            imported.Add(new(
                source,
                relative,
                "Dependency",
                package
            ));
        }
        if (apps.TryGetValue(app.Name, out var existing))
        {
            if (owners[app.Name] != owner || JsonSerializer.Serialize(existing) != JsonSerializer.Serialize(app)
                || !resources[app.Name].Select(f => f.Path).Zip(imported, (p, f) =>
                    File.ReadAllBytes(p).AsSpan().SequenceEqual(File.ReadAllBytes(f.Path))).All(equal => equal))
                throw Invalid("conflicting providers of " + app.Name);

            return;
        }
        roots.Add(Path.Combine(root, "lib"));
        Register(app, owner, imported);
    }

    private static string Safe(string path)
    {
        string relative = path.Replace('\\', '/');
        var parts = relative.Split('/');
        if (parts.Length < 2 || parts[0] is not ("priv" or "config" or "include" or "ebin")
            || parts.Any(p => p is "" or "." or ".." || p.IndexOfAny([':', '|', '*', '?', ';']) >= 0))
            throw Invalid("unsafe resource path " + path);

        return relative;
    }

    private void Register(ApplicationIndex app, string owner, List<ApplicationFile> assets)
    {
        if (!apps.TryAdd(app.Name, app))
            throw Invalid("duplicate application " + app.Name);
        owners.Add(app.Name, owner);
        resources.Add(app.Name, assets);
        foreach (string module in app.Modules)
            if (!modulePaths.TryAdd(Name(module), app.DirectoryName + "/ebin/"))
                throw Invalid("duplicate module " + module);
        files.AddRange(assets);
    }

    private void Create(
        string name,
        string file,
        string version,
        string fallback
    )
    {
        var properties = Descriptor(file, name);
        if (version == "")
            version = properties.TryGetValue("vsn", out var vsn) ? Term.Text(vsn.Value) : fallback;
        Version(version);
        var modules = Rows("Source").Select(r => Name(Path.GetFileNameWithoutExtension(r[1]))).ToList();
        var entries = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string prefix = "lib/" + name + "-" + version;
        string stage = Path.Combine(output, "application");
        string folder = Path.Combine(stage, prefix);
        Directory.CreateDirectory(Path.Combine(folder, "ebin"));
        foreach (var asset in Rows("Asset"))
        {
            string relative = Safe(asset[2] + "/" + (asset[3].Length == 0 ? Path.GetFileName(asset[1]) : asset[3]));
            if (!entries.TryAdd(relative, asset[1])
                || relative.StartsWith("ebin/", StringComparison.Ordinal) && relative.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                throw Invalid("reserved or duplicate resource " + relative);
            if (relative.StartsWith("ebin/", StringComparison.Ordinal) && relative.EndsWith(".beam", StringComparison.Ordinal))
            {
                string module = Name(BeamFile.Read(File.ReadAllBytes(asset[1])).Module);
                if (relative != "ebin/" + module + ".beam" || modules.Contains(module))
                    throw Invalid("invalid or duplicate BEAM resource " + relative);
                modules.Add(module);
            }
            if (relative.StartsWith("include/", StringComparison.Ordinal))
            {
                string header = Path.Combine(folder, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(header)!);
                File.Copy(asset[1], header, true);
            }
        }
        roots.Insert(0, Path.Combine(stage, "lib"));
        modules.Sort(StringComparer.Ordinal);
        var applications = Names("applications", ["kernel", "stdlib"]);
        var optional = Names("optional_applications", []);
        var included = Names("included_applications", []);
        foreach (string dependency in direct.Order(StringComparer.Ordinal))
            if (!included.Contains(dependency) && !applications.Contains(dependency))
                applications.Add(dependency);
        var requirements = new Dictionary<string, Requirement>(StringComparer.Ordinal);
        foreach (var row in Rows("Dependency"))
        {
            string dependency = Name(row[1]);
            if (!applications.Contains(dependency) && !included.Contains(dependency))
                applications.Add(dependency);
            if (Flag(row[4]) && !optional.Contains(dependency))
                optional.Add(dependency);
            if (!requirements.TryAdd(dependency, new(
                dependency,
                row[2],
                Flag(row[3]),
                optional.Contains(dependency)
            )))
                throw Invalid("duplicate dependency " + dependency);
        }
        if (optional.Except(applications).Any())
            throw Invalid("optional_applications must be listed in applications");
        foreach (var dependency in applications.Concat(included))
            requirements.TryAdd(dependency, new(
                dependency,
                "",
                false,
                optional.Contains(dependency)
            ));
        if (properties.TryGetValue("env", out var environment)
            && Cons.Items(environment.Value).Any(item => item is not TupleTerm { Items: [Atom, _] }))
            throw Invalid("invalid env in " + name);
        if (properties.TryGetValue("mod", out var mod) && mod.Value is not Nil
            && (mod.Value is not TupleTerm { Items: [Atom callback, _] } || !modules.Contains(callback.Name)))
            throw Invalid("mod must name an application callback module in " + name);
        var values = properties.Where(p => p.Key is not ("modules" or "vsn" or "applications" or "optional_applications"))
            .Select(p => p.Value.Raw).ToList();
        if (!properties.ContainsKey("description"))
            values.Add("{description,\"" + name + "\"}");
        if (!properties.ContainsKey("registered"))
            values.Add("{registered,[]}");
        values.Add("{vsn,\"" + version + "\"}");
        values.Add("{modules," + Atoms(modules) + "}");
        values.Add("{applications," + Atoms(applications) + "}");
        if (optional.Count != 0)
            values.Add("{optional_applications," + Atoms(optional) + "}");
        string descriptor = "ebin/" + name + ".app";
        string generated = Path.Combine(folder, descriptor);
        string text = "{application," + Quote(name) + ",[\n " + string.Join(",\n ", values) + "\n]}.\n";
        new Parser(text).ParseLiteralTerm();
        File.WriteAllText(generated, text);
        entries.Add(descriptor, generated);
        var app = new ApplicationIndex(
            name,
            version,
            modules.ToArray(),
            entries.Keys.ToArray(),
            requirements.Values.ToArray()
        );
        Register(app, "project", entries.Select(e => new ApplicationFile(e.Value, prefix + "/" + e.Key, "Own")).ToList());

        List<string> Names(string property, List<string> defaults) => properties.TryGetValue(property, out var item)
            ? Cons.Items(item.Value).Select(v => Name(AtomName(v))).Distinct().ToList() : defaults;

        static bool Flag(string value) => value.Length != 0 && bool.Parse(value);
    }

    internal string AutoStart { get; private set; } = "";

    internal string StartupData { get; private set; } = "";

    private string Encode(IEnumerable<ApplicationIndex> order, string configuration)
    {
        var payload = new List<Term>();
        var overrides = Cons.Items(new Parser(configuration).ParseLiteralTerm()).Cast<TupleTerm>()
            .ToDictionary(t => t.Items[0], t => t.Items[1]);
        var env = Term.A("env");
        foreach (var app in order)
        {
            var descriptor = resources[app.Name].Single(f => f.RelativePath == app.DirectoryName + "/ebin/" + app.Name + ".app");
            var spec = (TupleTerm)new Parser(File.ReadAllText(descriptor.Path)).ParseLiteralTerm();
            if (!spec.Items[1].Equals(Term.A(app.Name)))
                throw Invalid("descriptor name mismatch " + app.Name);
            var properties = Cons.Items(spec.Items[2]).Cast<TupleTerm>().ToDictionary(t => t.Items[0], t => t.Items[1]);
            var values = new Dictionary<Term, Term>();
            foreach (var list in new[] { properties.GetValueOrDefault(env, Nil.Value), overrides.GetValueOrDefault(spec.Items[1], Nil.Value) })
                foreach (var item in Cons.Items(list))
                {
                    if (item is not TupleTerm { Items: [Atom key, var value] })
                        throw Invalid("invalid env in " + app.Name);
                    values[key] = value;
                }
            properties[env] = Cons.From(values.Select(p => Term.Tuple(p.Key, p.Value)));
            var options = Cons.From(properties.Select(p => Term.Tuple(p.Key, p.Value)));
            payload.Add(Term.Tuple(Term.String(app.DirectoryName), Term.Tuple(spec.Items[0], spec.Items[1], options)));
        }

        return Convert.ToBase64String(ExternalTermFormat.Encode(Cons.From(payload)));
    }

    private void Finish()
    {
        var complete = new HashSet<string>();
        var visiting = new HashSet<string>();
        var order = new List<ApplicationIndex>();
        foreach (var app in apps.Values.OrderBy(a => a.Name, StringComparer.Ordinal))
            Visit(app);
        var configs = order.SelectMany(a => resources[a.Name]
            .Where(f => f.RelativePath.StartsWith(a.DirectoryName + "/config/", StringComparison.Ordinal)
                && f.RelativePath.EndsWith(".config", StringComparison.OrdinalIgnoreCase)))
            .Select(f => f.Path).ToArray();
        string merged = Merge(configs);
        if (configs.Length > 0)
        {
            string path = Path.Combine(output, "sys.config");
            File.WriteAllText(path, merged);
            files.Add(new(path, "sys.config", "Merged"));
        }
        var own = apps.Values.SingleOrDefault(a => owners[a.Name] == "project");
        File.WriteAllText(Path.Combine(output, "application.v1.json"), JsonSerializer.Serialize(own));
        if (apps.Count != 0)
        {
            if (executable)
                StartupData = Encode(order, merged);
            string path = Path.Combine(output, "applications.json");
            File.WriteAllText(path, JsonSerializer.Serialize(order, new JsonSerializerOptions { WriteIndented = true }));
            files.Add(new(path, "applications.json", "Merged"));
        }

        void Visit(ApplicationIndex app)
        {
            if (complete.Contains(app.Name))
                return;
            if (!visiting.Add(app.Name))
                throw Invalid("dependency cycle " + string.Join(" -> ", visiting.Append(app.Name)));
            foreach (var edge in app.Dependencies)
            {
                if (!apps.TryGetValue(edge.Name, out var dependency))
                {
                    if (executable && !edge.External && !edge.Optional && edge.Name is not ("kernel" or "stdlib"))
                        throw Invalid("missing dependency " + app.Name + " -> " + edge.Name);
                    continue;
                }
                if (edge.Version != "" && dependency.Version != edge.Version)
                    throw Invalid($"version conflict {app.Name} -> {edge.Name}: expected {edge.Version}, got {dependency.Version}");
                Visit(dependency);
            }
            visiting.Remove(app.Name);
            complete.Add(app.Name);
            order.Add(app);
        }
    }

    internal void Save(IReadOnlyDictionary<string, string>? images)
    {
        if (images != null)
            foreach (var (module, file) in images)
                files.Add(new(file, modulePaths.GetValueOrDefault(module, "ebin/") + module + ".beam", "Export"));
        if (files.Select(f => f.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Count)
            throw Invalid("duplicate output path");
        File.WriteAllText(Path.Combine(output, "application-files.json"), JsonSerializer.Serialize(files));
    }
}
