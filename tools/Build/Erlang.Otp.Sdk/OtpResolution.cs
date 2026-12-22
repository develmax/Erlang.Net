using System.Text.Json;

internal static class OtpResolution
{
    internal static void Resolve(string input)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(input))!;
        string catalog = Path.Combine(AppContext.BaseDirectory, "catalog.json");
        var modules = JsonSerializer.Deserialize<Dictionary<string, OtpModule>>(File.ReadAllText(catalog))!;
        string[] lines = File.ReadAllLines(input);
        string policy = lines[0]["default=".Length..];
        var roots = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in lines.Skip(1))
        {
            string[] parts = line.Split('=');
            if (parts.Length != 2 || !roots.TryAdd(parts[0], parts[1]))
                throw new InvalidDataException(OtpDiagnostics.Duplicate + line);
        }
        string[] explicitModes = roots.Values.Where(v => v != "").Distinct().ToArray();
        if (policy == "")
            policy = explicitModes is ["Clr" or "Beam"] ? explicitModes[0] : "Auto";
        if (policy is not ("Auto" or "Managed" or "Beam" or "Clr"))
            throw new InvalidDataException(OtpDiagnostics.Policy + policy);
        var plan = new SortedDictionary<string, OtpChoice>(StringComparer.Ordinal);
        var packages = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var name in roots.Keys)
            Visit(name, "project");

        if (plan.Values.All(c => c.Backend == "Managed"))
            packages.Add("Erlang.Otp.Kernel.Managed");
        Write("packages.txt", string.Join('\n', packages));
        Write("plan.json", JsonSerializer.Serialize(plan, new JsonSerializerOptions { WriteIndented = true }));
        Write("OtpApplication.g.cs", OtpHost.Generate(plan, modules));

        void Visit(string name, string parent)
        {
            if (plan.ContainsKey(name))
                return;
            if (!modules.TryGetValue(name, out var module))
                throw new InvalidDataException(OtpDiagnostics.Missing + parent + " -> " + name);
            string backend = roots.GetValueOrDefault(name, "");
            if (backend == "")
                backend = policy;
            if (backend == "Auto")
                backend = module.Managed == null ? "Beam" : "Managed";
            string[] dependencies = backend switch
            {
                "Managed" when module.Managed != null => module.Managed,
                "Beam" or "Clr" => module.Imports,
                _ => throw new InvalidDataException(OtpDiagnostics.Variant + name + " / " + backend)
            };
            string package = "Erlang.Otp." + module.App + "." + backend;
            packages.Add(package);
            plan.Add(name, new(
                backend,
                package,
                dependencies,
                parent
            ));
            foreach (string dependency in dependencies)
                Visit(dependency, name);
        }

        void Write(string file, string contents)
        {
            string path = Path.Combine(dir, file);
            if (!File.Exists(path) || File.ReadAllText(path) != contents)
                File.WriteAllText(path, contents);
        }
    }
}
