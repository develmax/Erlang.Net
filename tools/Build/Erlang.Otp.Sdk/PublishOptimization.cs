using System.Text;
using System.Text.Json;

internal static partial class PublishReport
{
    private sealed record Option(
        string Goal,
        string[] Settings,
        string[] ChangedModules,
        string[] Blockers,
        string[] Packages,
        string[] Files,
        long? EstimatedRemovedBytes
    );
    private sealed record Comparison(
        long BeforeBytes,
        long SavedBytes,
        string[] RemovedFiles,
        string[] AddedFiles
    );
    private sealed record Analysis(
        long? PublishedBytes,
        SortedDictionary<string, long> FileBytes,
        string[] TransitiveReferences,
        List<Option> Options,
        Comparison? Comparison
    );

    private static Analysis Analyze(
        string[] app,
        string[] delivery,
        SortedDictionary<string, Node> nodes,
        HashSet<string> variants,
        Module[] modules,
        List<Image> images,
        Engine[] engines,
        List<string> unknown,
        string[][] files
    )
    {
        var sizes = new SortedDictionary<string, long>(StringComparer.Ordinal);
        bool complete = true;
        foreach (var row in files)
        {
            string relative = row[1].Replace('\\', '/');
            string path = Path.Combine(delivery[1], relative);
            if (File.Exists(path))
                sizes[relative] = new FileInfo(path).Length;
            else
                complete = false;
        }
        long? total = complete ? sizes.Values.Sum() : null;
        var roots = nodes.Values.Where(n => n.Reasons.Count != 0).Select(n => n.Id).ToHashSet(Ids);
        var reachable = Reach(nodes, roots);
        var redundant = nodes.Values.Where(n => n.Reasons.Contains("PackageReference") && n.Parents.Count > 0
            && Reach(nodes, roots.Where(id => !Ids.Equals(id, n.Id))).Contains(n.Id)).Select(n => n.Id).ToArray();
        var options = new List<Option>();
        // OTP family metapackages pull every implementation. The resolved
        // module plan already roots the individual packages it needs.
        var families = nodes.Values.Where(n => n.Reasons.SetEquals(["PackageReference"])
            && n.Id.StartsWith("Erlang.Otp.", StringComparison.OrdinalIgnoreCase) && n.Files.Count == 0
            && n.Dependencies.Contains(n.Id + ".Clr", Ids) && n.Dependencies.Contains(n.Id + ".Beam", Ids)
            && modules.Any(m => m.Kind == "OTP" && m.Providers.Any(p => p.StartsWith(n.Id + ".", StringComparison.OrdinalIgnoreCase))))
            .Select(n => n.Id).ToHashSet(Ids);
        if (families.Count > 0)
        {
            var actions = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string family in families)
                actions.Add($"Remove PackageReference to {family} after checking dynamic usage. Keep ErlangOtp requirements.");
            Evaluate(
                "Use planned OTP packages",
                families,
                actions,
                [],
                [],
                null
            );
        }
        var users = modules.Where(m => m.Kind == "User").ToDictionary(m => m.Name, StringComparer.Ordinal);
        if (app[4] == "DotNet" && unknown.Count == 0 && users.Values.All(m => m.Selected is "Clr" or "Beam" && m.Reason != "Unavailable override"))
        {
            var unused = new HashSet<string>(Ids);
            var pins = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string id in variants)
            {
                var members = images.Where(i => Ids.Equals(i.File, id + ".dll")).ToArray();
                if (members.Length == 0 || members.Any(i => i.Backend == "Both" || users[i.Name].Selected == i.Backend))
                    continue;
                unused.Add(id);
                foreach (var member in members)
                    pins.Add(Pin(member.Name, users[member.Name].Selected));
            }
            if (unused.Count != 0)
                Evaluate(
                    "Keep startup selections",
                    unused,
                    pins,
                    [],
                    [],
                    null
                );
        }
        foreach (var engine in engines.Where(e => e.Published))
        {
            string backend = engine.Name;
            string other = backend == "Beam" ? "Clr" : "Beam";
            string runtime = backend == "Beam" ? "Erlang.Net.Runtime" : "Erlang.Net.Runtime.Clr";
            var remove = new HashSet<string>(families, Ids);
            var settings = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string family in families)
                settings.Add($"Remove PackageReference to {family} after checking dynamic usage. Keep ErlangOtp requirements.");
            var blockers = new SortedSet<string>(StringComparer.Ordinal);
            var changed = new SortedSet<string>(StringComparer.Ordinal);
            if (app[4] == "Both" && backend == "Beam")
                blockers.Add("ErlangHost=Both requires BEAM export. Review ErlangHost=DotNet.");
            foreach (var item in users.Values.Where(m => m.Reason == "Unavailable override" || m.Selected == "Unknown"))
                blockers.Add("Verify startup selection of " + item.Name);
            foreach (string file in unknown)
                blockers.Add("Missing inventory in " + file);
            foreach (var m in modules.Where(m => m.Kind == "OTP" && m.Selected == backend))
                blockers.Add($"Review ErlangOtp Include=\"{m.Name}\" Backend=\"{other}\" or Managed if supported. Restore the new OTP graph.");
            var source = images.Where(i => Ids.Equals(i.File, app[1] + ".dll")).ToArray();
            if (nodes.TryGetValue(runtime, out var implicitRoot) && implicitRoot.Reasons.Contains("Application source backend"))
            {
                if (source.Length == 0 || source.Any(i => i.Backend == backend))
                    blockers.Add($"Recompile application sources with ErlangBackend={other} and check ErlangSource overrides.");
                else
                {
                    remove.Add(runtime);
                    settings.Add("ErlangBackend=" + other);
                    if (variants.Count > 0)
                        settings.Add("ErlangLibraryBackend=" + app[5]);
                    foreach (var item in source.Where(i => i.Backend == "Both"))
                    {
                        settings.Add($"ErlangSource {item.Name}.erl Backend={other}");
                        if (users[item.Name].Selected != other)
                        {
                            changed.Add(item.Name);
                            settings.Add(Pin(item.Name, other));
                        }
                    }
                }
            }
            foreach (string id in variants.Where(id => id.EndsWith("." + backend, StringComparison.OrdinalIgnoreCase)))
            {
                string sibling = id[..id.LastIndexOf('.')] + "." + other;
                var members = images.Where(i => Ids.Equals(i.File, id + ".dll")).ToArray();
                if (app[4] == "" || members.Length == 0 || !variants.Contains(sibling)
                    || members.Any(i => !images.Any(j => Ids.Equals(j.File, sibling + ".dll") && j.Name == i.Name && j.Backend == other)))
                {
                    blockers.Add($"Review {id} with ErlangLibraryBackend={other} and module overrides. Verify {sibling} and host registration.");
                    continue;
                }
                remove.Add(id);
                foreach (var item in members)
                {
                    settings.Add(Pin(item.Name, other));
                    if (users[item.Name].Selected != other)
                        changed.Add(item.Name);
                }
            }
            Evaluate(
                "Remove " + backend,
                remove,
                settings,
                changed,
                blockers,
                engine
            );
        }

        return new Analysis(
            total,
            sizes,
            redundant,
            options,
            Compare(
                app,
                delivery[2],
                total,
                sizes
            )
        );

        void Evaluate(
            string goal,
            HashSet<string> remove,
            SortedSet<string> settings,
            SortedSet<string> changed,
            SortedSet<string> blockers,
            Engine? engine
        )
        {
            // Explicit references survive even when the same package is an implicit root.
            var retained = Reach(nodes, roots.Where(id => !remove.Contains(id) || (!families.Contains(id) && nodes[id].Reasons.Contains("PackageReference"))));
            if (engine != null)
            {
                string engineId = "Erlang.Net.Runtime." + engine.Name;
                if (!nodes.ContainsKey(engineId) || !nodes[engineId].Files.Contains("Erlang.Runtime." + engine.Name + ".dll"))
                    blockers.Add("Engine file has no verified package owner.");
                if (retained.Contains(engineId))
                {
                    foreach (string path in engine.Paths.Where(p => !remove.Contains(p.Split(" -> ")[0])))
                        blockers.Add("Retained by " + path);
                    if (blockers.Count == 0)
                        blockers.Add("Retained by an explicit or transitive dependency.");
                }
            }
            var dropped = nodes.Values.Where(n => reachable.Contains(n.Id) && !retained.Contains(n.Id)).ToArray();
            if (engine == null && (dropped.Length == 0 || !dropped.Any(n => n.Files.Count > 0)))
                return;
            var remaining = nodes.Values.Except(dropped).SelectMany(n => n.Files).ToHashSet(StringComparer.Ordinal);
            var removed = dropped.SelectMany(n => n.Files).Except(remaining).Order(StringComparer.Ordinal).ToArray();
            bool feasible = blockers.Count == 0;
            options.Add(new Option(
                goal,
                settings.ToArray(),
                changed.ToArray(),
                blockers.ToArray(),
                feasible ? dropped.Select(n => n.Id).ToArray() : [],
                feasible ? removed : [],
                feasible && complete ? removed.Sum(f => sizes[f]) : null
            ));
        }
    }

    private static string Pin(string name, string backend) => $"ErlangModuleOverride Include=\"{name}\" Backend=\"{backend}\"";

    private static HashSet<string> Reach(SortedDictionary<string, Node> nodes, IEnumerable<string> roots)
    {
        var seen = new HashSet<string>(Ids);
        var pending = new Stack<string>(roots);
        while (pending.TryPop(out var id))
        {
            if (!seen.Add(id) || !nodes.TryGetValue(id, out var node))
                continue;
            foreach (string dependency in node.Dependencies)
                pending.Push(dependency);
        }

        return seen;
    }

    private static Comparison? Compare(
        string[] app,
        string baseline,
        long? total,
        SortedDictionary<string, long> sizes
    )
    {
        if (baseline.Length == 0)
            return null;
        using var document = JsonDocument.Parse(File.ReadAllBytes(baseline));
        var root = document.RootElement;
        if (root.GetProperty("Application").GetString() != app[1] || root.GetProperty("Framework").GetString() != app[2]
            || root.GetProperty("RuntimeIdentifier").GetString() != app[3] || total == null
            || !root.TryGetProperty("Optimization", out var previous) || !previous.GetProperty("PublishedBytes").TryGetInt64(out long before))
            throw new InvalidDataException("Expected a sized baseline for the same application, framework and runtime identifier.");
        var original = previous.GetProperty("FileBytes").EnumerateObject().Select(p => p.Name).ToArray();

        return new(
            before,
            before - total.Value,
            original.Except(sizes.Keys).ToArray(),
            sizes.Keys.Except(original).ToArray()
        );
    }

    private static void WriteOptimization(StringBuilder text, Analysis analysis)
    {
        string Safe(string s) => System.Net.WebUtility.HtmlEncode(s);
        text.AppendLine("## Publication size and alternatives").AppendLine();
        text.AppendLine($"Published bytes: {analysis.PublishedBytes?.ToString() ?? "unknown"}").AppendLine();
        if (analysis.Comparison is { } diff)
            text.AppendLine($"Measured bytes saved against baseline: {diff.SavedBytes} (before: {diff.BeforeBytes})").AppendLine();
        foreach (string id in analysis.TransitiveReferences)
            text.AppendLine($"- Review direct reference to {Safe(id)}. A transitive route remains. Check version and build assets. No file savings assumed.");
        text.AppendLine().AppendLine("Evaluate each alternative separately. Estimates count disappearing package files only. Rebuild to measure the net change. Removing alternatives can disable launch-time switching or dynamic loading.").AppendLine();
        foreach (var option in analysis.Options)
        {
            text.AppendLine($"### {option.Goal}").AppendLine();
            foreach (string blocker in option.Blockers)
                text.AppendLine("- Blocked: " + Safe(blocker));
            foreach (string setting in option.Settings)
                text.AppendLine("- Action: " + Safe(setting));
            if (option.ChangedModules.Length > 0)
                text.AppendLine("- Changed startup choices: " + Safe(string.Join(", ", option.ChangedModules)));
            if (option.Packages.Length > 0)
                text.AppendLine("- Packages removed: " + Safe(string.Join(", ", option.Packages)));
            if (option.EstimatedRemovedBytes is long bytes)
                text.AppendLine($"- Estimated package bytes removed: {bytes}");
            text.AppendLine();
        }
    }
}
