using System.Text.Json;
using System.Text.RegularExpressions;

internal static class VariantResolver
{
    private const string InvalidMode = "Expected Clr, Beam or Both for ErlangLibraryBackend: ";
    private const string InvalidOverride = "Invalid or duplicate ErlangModuleOverride: ";
    private const string InvalidCatalog = "Invalid or ambiguous Erlang module catalog: ";
    private const string MissingCatalog = "Missing Erlang module catalog: ";

    internal static int Run(string assets, string framework, string input)
    {
        try
        {
            Resolve(assets, framework, input);

            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Erlang SDK : error ERLVAR001: " + error.Message);

            return 1;
        }
    }

    private static void Resolve(string assets, string framework, string input)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(input))!;
        string[] lines = File.ReadAllLines(input);
        string mode = lines[0]["mode=".Length..];
        string host = lines[1]["host=".Length..];
        if (mode is not ("Clr" or "Beam" or "Both"))
            throw new InvalidDataException(InvalidMode + mode);
        var pins = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in lines.Skip(2))
        {
            string[] parts = line.Split('=');
            if (parts.Length != 2 || parts[1] is not ("Clr" or "Beam") || !pins.TryAdd(parts[0], parts[1]))
                throw new InvalidDataException(InvalidOverride + line);
        }

        using var graph = JsonDocument.Parse(File.ReadAllBytes(assets));
        var root = graph.RootElement;
        var folders = root.GetProperty("packageFolders").EnumerateObject().Select(f => f.Name).ToArray();
        var libraries = root.GetProperty("libraries");
        string catalog = $"erlang/{framework}/modules.v1.txt";
        var selected = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var references = new List<string>();
        var defaults = new List<string>();
        foreach (var node in root.GetProperty("targets").GetProperty(framework).EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (node.Value.GetProperty("type").GetString() != "package")
                continue;
            var library = libraries.GetProperty(node.Name);
            if (!library.GetProperty("files").EnumerateArray().Any(f => f.GetString() == catalog))
                continue;
            string relative = library.GetProperty("path").GetString()!;
            string file = folders.Select(folder => Path.Combine(folder, relative, catalog)).FirstOrDefault(File.Exists)
                ?? throw new InvalidDataException(MissingCatalog + node.Name);
            string[] modules = File.ReadAllLines(file);
            if (modules.Length == 0)
                throw new InvalidDataException(InvalidCatalog + node.Name);
            bool beam = host is "Both" or "Otp";
            bool clr = false;
            foreach (string module in modules)
            {
                string choice = host == "Otp" ? "Beam" : pins.GetValueOrDefault(module, mode);
                if (!Regex.IsMatch(module, "^[a-z][a-zA-Z0-9_]*$") || !selected.TryAdd(module, choice))
                    throw new InvalidDataException(InvalidCatalog + node.Name + " / " + module);
                clr |= choice is "Clr" or "Both";
                beam |= choice is "Beam" or "Both";
            }
            // A mixed family installs both assemblies. Retain the application's
            // single-backend policy for modules without an explicit override.
            if (clr && beam && mode != "Both")
                defaults.AddRange(modules.Where(module => !pins.ContainsKey(module)));
            string[] identity = node.Name.Split('/');
            if (clr)
                references.Add($"{identity[0]}.Clr|[{identity[1]}]");
            if (beam)
                references.Add($"{identity[0]}.Beam|[{identity[1]}]");
        }
        File.WriteAllLines(Path.Combine(dir, "references.txt"), references);
        File.WriteAllLines(Path.Combine(dir, "defaults.txt"), defaults);
        File.WriteAllText(Path.Combine(dir, "modules.json"), JsonSerializer.Serialize(selected));
    }
}
