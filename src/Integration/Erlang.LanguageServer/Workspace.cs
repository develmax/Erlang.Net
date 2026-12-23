using System.Collections.Concurrent;

namespace Erlang.LanguageServer;

internal sealed class Workspace : IDisposable, IAnalysisWorkspace
{
    IEnumerable<AnalysisModule> IAnalysisWorkspace.Modules(string name) => Modules(name);

    public IEnumerable<AnalysisModule> Sources() => Documents().Where(x => x.FilePath.EndsWith(".erl"));

    private static readonly Dictionary<string, string> Libraries = BundledHeaders();

    private static Dictionary<string, string> BundledHeaders()
    {
        var result = new Dictionary<string, string>();
        string root = Path.Combine(AppContext.BaseDirectory, "headers");
        if (!Directory.Exists(root)) return result;
        foreach (var path in Directory.EnumerateFiles(root, "*.hrl", SearchOption.AllDirectories))
        {
            var project = path.Split(Path.DirectorySeparatorChar).FirstOrDefault(x => x.EndsWith(".Beam"));
            if (project == null) continue;
            string app = System.Text.RegularExpressions.Regex.Replace(project.Split('.')[2], "([a-z])([A-Z])", "$1_$2").ToLowerInvariant();
            result[$"{app}/include/{Path.GetFileName(path)}"] = path;
        }

        return result;
    }

    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly Dictionary<string, string> buffers = new(Paths);
    private readonly Dictionary<string, Document> cache = new(Paths);
    private readonly HashSet<string> files = new(Paths);
    private readonly Dictionary<string, FileSystemWatcher> watchers = new(Paths);
    private readonly ConcurrentQueue<string> updates = new();

    internal PersistentLookupTable Packages { get; set; } = new();

    private readonly Dictionary<string, (DateTime Stamp, NuGetAnalysis.Resolution Data)> restored = new(Paths);
    private readonly Dictionary<string, string> manifests = new(Paths);

    public PersistentLookupTable ReferencesFor(AnalysisModule source)
    {
        if (Batch || source is not Document doc || !manifests.TryGetValue(doc.FilePath, out var manifest)) return Packages;
        if (!restored.TryGetValue(manifest, out var state))
        {
            var stamp = File.GetLastWriteTimeUtc(manifest);
            state = (stamp, File.Exists(manifest) ? NuGetAnalysis.Load(manifest) : new(new(), [], []));
            restored[manifest] = state;
        }
        foreach (var warning in state.Data.Warnings) doc.Report(
            0,
            "package-table",
            warning,
            2
        );

        return state.Data.Table;
    }

    public bool Batch { get; private set; }

    public void Load(IEnumerable<string> inputs)
    {
        Batch = true;
        files.UnionWith(inputs);
    }

    public bool BlocksRename(Function key) => cache.Values.Any(x => x.BlocksRename(key));

    public IEnumerable<string> PendingBuffers => buffers.Keys.Where(path => !cache.ContainsKey(path));

    public bool Unresolved => Partial || cache.Values.Any(d => d.Tokens.Count == 0);

    public int Parsed { get; private set; }
    public bool Partial { get; private set; }
    private readonly Dictionary<Function, HashSet<Document>> references = [];
    private readonly HashSet<string> pendingIndex = new(Paths);

    public IEnumerable<Document> References(Function key)
    {
        // Resolve new and invalidated files only. The reverse index survives
        // repeated references and rename requests.
        foreach (string path in pendingIndex.ToArray()) Get(path);

        return references.TryGetValue(key, out var matches) ? matches : [];
    }

    private void Drop(string path)
    {
        if (cache.Remove(path, out var old))
        {
            foreach (var key in old.Symbols.Select(s => s.Key).Distinct())
            {
                if (!references.TryGetValue(key, out var owners)) continue;
                owners.Remove(old);
                if (owners.Count == 0) references.Remove(key);
            }
        }
        if (files.Contains(path) || buffers.ContainsKey(path)) pendingIndex.Add(path);
        else pendingIndex.Remove(path);
    }

    public void Add(string root)
    {
        if (watchers.ContainsKey(root) || !Directory.Exists(root)) return;
        var watcher = new FileSystemWatcher(root) { IncludeSubdirectories = true };
        watcher.Changed += (_, e) => Notify(e.FullPath);
        watcher.Created += (_, e) => Notify(e.FullPath);
        watcher.Deleted += (_, e) => Notify(e.FullPath);
        watcher.Renamed += (_, e) =>
        {
            Notify(e.OldFullPath);
            Notify(e.FullPath);
        };
        watcher.Error += (_, _) => updates.Enqueue("");
        watcher.EnableRaisingEvents = true;
        watchers.Add(root, watcher);
        Scan(root);
    }

    private static bool Source(string path) => Path.GetExtension(path) is ".erl" or ".hrl";

    private static bool Skip(string dir) => dir is "obj" or "bin" or "node_modules" or "_build" or "artifacts" || dir.StartsWith('.');

    private void Notify(string path)
    {
        if (Source(path) || Directory.Exists(path) && !Skip(Path.GetFileName(path))) updates.Enqueue(path);
    }

    private void Scan(string root)
    {
        var pending = new Queue<string>();
        pending.Enqueue(root);
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden };
        int remaining = 8192;
        while (pending.TryDequeue(out var dir))
        {
            if (--remaining == 0 || files.Count >= 8192)
            {
                Partial = true;

                return;
            }
            try
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(dir, "*", options))
                {
                    if (Directory.Exists(entry))
                    {
                        if (!Skip(Path.GetFileName(entry))) pending.Enqueue(entry);
                    }
                    else if (Source(entry) && files.Add(entry)) pendingIndex.Add(entry);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Partial = true;
            }
        }
    }

    public void Refresh()
    {
        foreach (var (file, state) in restored.ToArray())
        {
            if (File.GetLastWriteTimeUtc(file) == state.Stamp) continue;
            restored.Remove(file);
            // Closed callees can also depend on packages. Their previous
            // summaries cannot be reused after a restore.
            foreach (var path in cache.Keys.ToArray()) Drop(path);
        }
        var changed = new HashSet<string>(Paths);
        while (updates.TryDequeue(out var path)) changed.Add(path);
        foreach (var path in changed)
        {
            if (path == "")
            {
                files.Clear();
                cache.Clear();
                references.Clear();
                pendingIndex.Clear();
                pendingIndex.UnionWith(buffers.Keys);
                foreach (var root in watchers.Keys) Scan(root);
                continue;
            }
            if (buffers.ContainsKey(path)) continue;
            if (!watchers.Keys.Any(root =>
            {
                string relative = Path.GetRelativePath(root, path);

                return !Path.IsPathRooted(relative) && !relative.Split(Path.DirectorySeparatorChar).Any(Skip);
            })) continue;
            if (Directory.Exists(path))
            {
                if (new DirectoryInfo(path).LinkTarget == null) Scan(path);
            }
            else if (File.Exists(path)) files.Add(path);
            else files.Remove(path);
            Invalidate(path);
        }
    }

    public string Apply(string path, System.Text.Json.JsonElement changes)
    {
        var text = buffers[path];
        foreach (var change in changes.EnumerateArray())
        {
            var replacement = change.GetProperty("text").GetString()!;
            if (!change.TryGetProperty("range", out var range))
            {
                text = replacement;
                continue;
            }

            int Offset(string name)
            {
                var point = range.GetProperty(name);
                int line = point.GetProperty("line").GetInt32();
                int index = 0;
                for (int i = 0; i < line; i++)
                {
                    index = text.IndexOf('\n', index) + 1;
                    if (index == 0) throw new ArgumentException("Invalid edit range");
                }

                return index + point.GetProperty("character").GetInt32();
            }
            text = text[..Offset("start")] + replacement + text[Offset("end")..];
        }

        return text;
    }

    public void Change(string path, string? text)
    {
        if (text != null && !buffers.ContainsKey(path))
        {
            // A standalone editor window may not advertise a workspace root.
            // Prefer the nearest Erlang project so siblings of src/ are visible.
            var folder = new DirectoryInfo(Path.GetDirectoryName(path)!);
            var project = folder;
            try
            {
                while (project?.Parent != null && !project.EnumerateFiles("*.erlproj").Any())
                    project = project.Parent;
                if (project?.Parent != null)
                {
                    Add(project.FullName);
                    manifests[path] = Path.Combine(project.FullName, "obj", "project.assets.json");
                }
                else if (watchers.Count == 0) Add(folder.FullName);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Partial = true;
            }
        }
        if (text == null)
        {
            buffers.Remove(path);
            manifests.Remove(path);
            if (!File.Exists(path)) files.Remove(path);
            else if (Source(path)) files.Add(path);
        }
        else buffers[path] = text;
        Invalidate(path);
    }

    private void Invalidate(string path)
    {
        var pending = new Queue<string>();
        pending.Enqueue(path);
        while (pending.TryDequeue(out var changed))
        {
            Drop(changed);
            string module = Path.GetFileNameWithoutExtension(changed);
            foreach (var pair in cache.ToArray())
            {
                bool affected = changed.EndsWith(".hrl")
                    ? pair.Value.Headers.Contains(changed, Paths) || pair.Value.MissingHeader
                    : pair.Value.Dependencies.Contains(module);
                if (!affected) continue;
                Drop(pair.Key);
                pending.Enqueue(pair.Key);
            }
        }
    }

    private string? Read(string path)
    {
        if (buffers.TryGetValue(path, out var text)) return text;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 2097152 || info.LinkTarget != null)
            {
                Partial = true;

                return null;
            }

            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Partial = true;

            return null;
        }
    }

    public (string Path, string Text)? Include(string from, string name, bool library)
    {
        if (Path.IsPathRooted(name) || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
        var folder = Path.GetDirectoryName(from)!;
        var candidates = new List<string> { Path.GetFullPath(name, folder), Path.GetFullPath("../include/" + name, folder) };
        var suffix = "/" + name.Replace('\\', '/');
        if (library) candidates.AddRange(files.Where(x => x.Replace('\\', '/').EndsWith(suffix, StringComparison.Ordinal)));
        foreach (var file in candidates)
            if ((files.Contains(file) || buffers.ContainsKey(file) || Libraries.ContainsValue(file)) && Read(file) is { } source) return (file, source);
        if (library && Libraries.TryGetValue(name, out var bundled) && Read(bundled) is { } text)
            return (bundled, text);

        return null;
    }

    public Document? Get(string path)
    {
        pendingIndex.Remove(path);
        if (cache.TryGetValue(path, out var existing)) return existing;
        if (Read(path) is not { } text) return null;
        Parsed++;

        var doc = new Document(
            path,
            text,
            buffers.ContainsKey(path),
            this
        );
        foreach (var key in doc.Symbols.Select(s => s.Key).Distinct())
        {
            if (!references.TryGetValue(key, out var owners)) references[key] = owners = [];
            owners.Add(doc);
        }

        cache[path] = doc;
        if (buffers.ContainsKey(path)) doc.Analyze(this);

        return doc;
    }

    public IEnumerable<string> ModuleNames() => files.Concat(buffers.Keys).Where(x => x.EndsWith(".erl"))
        .Select(x => cache.TryGetValue(x, out var doc) ? doc.Module : Path.GetFileNameWithoutExtension(x));

    public IEnumerable<Document> Modules(string module)
    {
        foreach (var path in buffers.Keys.Concat(files).Distinct(Paths))
        {
            if (!path.EndsWith(".erl")) continue;
            if (cache.TryGetValue(path, out var known))
            {
                if (known.Module == module) yield return known;
            }
            else if (Path.GetFileNameWithoutExtension(path) == module && Get(path) is { } doc && doc.Module == module)
                yield return doc;
        }
    }

    public IEnumerable<Document> Documents()
    {
        foreach (var path in buffers.Keys.Concat(files).Distinct(Paths))
            if (Get(path) is { } doc) yield return doc;
    }

    public void Dispose()
    {
        foreach (var watcher in watchers.Values) watcher.Dispose();
    }
}
