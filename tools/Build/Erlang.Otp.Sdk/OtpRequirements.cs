using System.Text.Json;

internal static class OtpRequirements
{
    internal static IEnumerable<(string Package, string Name, string Backend)> Read(string assets, string framework)
    {
        if (assets == "-")
            yield break;
        using var graph = JsonDocument.Parse(File.ReadAllBytes(assets));
        var root = graph.RootElement;
        var folders = root.GetProperty("packageFolders").EnumerateObject().Select(p => p.Name).ToArray();
        var libraries = root.GetProperty("libraries");
        string manifest = $"erlang/{framework}/otp.v1.json";
        foreach (var node in root.GetProperty("targets").GetProperty(framework).EnumerateObject().OrderBy(n => n.Name, StringComparer.Ordinal))
        {
            if (node.Value.GetProperty("type").GetString() != "package")
                continue;
            var library = libraries.GetProperty(node.Name);
            if (!library.GetProperty("files").EnumerateArray().Any(file => file.GetString() == manifest))
                continue;
            string relative = library.GetProperty("path").GetString()!;
            string path = folders.Select(folder => Path.Combine(folder, relative, manifest)).FirstOrDefault(File.Exists)
                ?? throw new FileNotFoundException(OtpDiagnostics.Manifest + node.Name);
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
