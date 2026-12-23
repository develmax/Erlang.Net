using System.Text.Json;

internal static class OtpRequirements
{
    private static string ProjectPath(JsonElement root, JsonElement library)
    {
        string host = root.GetProperty("project").GetProperty("restore").GetProperty("projectPath").GetString()!;

        return Path.GetFullPath(library.GetProperty("msbuildProject").GetString()!, Path.GetDirectoryName(host)!);
    }

    internal static void WriteProjects(string assets, string framework, string output)
    {
        using var graph = JsonDocument.Parse(File.ReadAllBytes(assets));
        var root = graph.RootElement;
        var libraries = root.GetProperty("libraries");
        var projects = root.GetProperty("targets").GetProperty(framework).EnumerateObject()
            .Where(node => node.Value.GetProperty("type").GetString() == "project")
            .Select(node => ProjectPath(root, libraries.GetProperty(node.Name)));
        File.WriteAllLines(output, projects);
    }

    internal static IEnumerable<(string Package, string Name, string Backend)> Read(string assets, string framework, string index)
    {
        if (assets == "-")
            yield break;
        using var graph = JsonDocument.Parse(File.ReadAllBytes(assets));
        var root = graph.RootElement;
        var local = File.ReadLines(index).Skip(1).Select(line => line.Split('|', 2))
            .ToDictionary(
                pair => Path.GetFullPath(pair[0]),
                pair => pair[1],
                OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal
            );
        var folders = root.GetProperty("packageFolders").EnumerateObject().Select(p => p.Name).ToArray();
        var libraries = root.GetProperty("libraries");
        string manifest = $"erlang/{framework}/otp.v1.json";
        foreach (var node in root.GetProperty("targets").GetProperty(framework).EnumerateObject().OrderBy(n => n.Name, StringComparer.Ordinal))
        {
            var library = libraries.GetProperty(node.Name);
            string? path;
            if (node.Value.GetProperty("type").GetString() == "project")
            {
                if (!local.TryGetValue(ProjectPath(root, library), out path))
                    continue;
            }
            else if (node.Value.GetProperty("type").GetString() == "package")
            {
                if (!library.GetProperty("files").EnumerateArray().Any(file => file.GetString() == manifest))
                    continue;
                string relative = library.GetProperty("path").GetString()!;
                path = folders.Select(folder => Path.Combine(folder, relative, manifest)).FirstOrDefault(File.Exists)
                    ?? throw new FileNotFoundException(OtpDiagnostics.Manifest + node.Name);
            }
            else
                continue;
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var requirement in document.RootElement.EnumerateObject())
            {
                if (!seen.Add(requirement.Name) || requirement.Value.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException(OtpDiagnostics.Duplicate + node.Name + " / " + requirement.Name);

                string backend = requirement.Value.GetString()!;
                if (backend is not ("" or "Auto" or "Managed" or "Clr" or "Beam"))
                    throw new InvalidDataException(OtpDiagnostics.Variant + node.Name + " / " + requirement.Name);

                yield return (node.Name, requirement.Name, backend);
            }
        }
    }
}
