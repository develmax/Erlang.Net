using System.Text.Json;
using System.Text.RegularExpressions;

namespace Erlang.LanguageServer;

internal static class Catalog
{
    internal record Entry(
        string Module,
        string Name,
        string[] Parameters,
        string Documentation,
        bool Bif
    )
    {
        public Function Key => new(Module, Name, Parameters.Length);
        public string Signature => $"{Module}:{Name}({string.Join(", ", Parameters)})";
    }

    private static string BehaviourFile => Path.Combine(AppContext.BaseDirectory, "otp.behaviours.json");
    private static readonly Lazy<Dictionary<string, Function[]>> Behaviours = new(() =>
        JsonSerializer.Deserialize<Dictionary<string, Function[]>>(File.ReadAllBytes(BehaviourFile))!);

    public static Function[]? Required(string module) => Behaviours.Value.GetValueOrDefault(module);

    private static string FileName => Path.Combine(AppContext.BaseDirectory, "otp.api.json");

    private static readonly Lazy<ILookup<string, Entry>> Entries = new(() =>
        JsonSerializer.Deserialize<Entry[]>(File.ReadAllBytes(FileName))!.ToLookup(x => x.Module));

    public static IEnumerable<Entry> For(string module) => Entries.Value[module];

    public static IEnumerable<string> Modules => Entries.Value.Select(g => g.Key);

    // Use the compiler scanner so commas in types, binary syntax, quoted atoms and
    // function types do not change the exported arity.
    private static string[]? Parameters(string source, int start)
    {
        int end = start;
        while (end < source.Length && end - start <= 16384)
        {
            end = source.IndexOf('.', end);
            if (end < 0 || end + 1 == source.Length || char.IsWhiteSpace(source[end + 1]) || source[end + 1] == '%') break;
            end++;
        }
        if (end < 0 || end >= source.Length || end - start > 16384) return null;
        string spec = source[start..(end + 1)];
        List<Erlang.Compiler.Token> tokens;
        try
        {
            tokens = Erlang.Compiler.Lexer.Scan(spec);
        }
        catch (Erlang.Compiler.CompileException)
        {
            return null;
        }
        var names = new List<string>();
        int first = 0, level = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind != "symbol") continue;
            if (level == 0 && token.Text is "," or ")")
            {
                if (i > first)
                {
                    string value = tokens[first].Kind == "variable" && tokens[first].Text != "_"
                        ? tokens[first].Text
                        : Regex.Replace(spec[tokens[first].Start..token.Start].Trim(), @"\s+", " ");
                    names.Add(value.Length > 72 ? $"Arg{names.Count + 1}" : value);
                }
                if (token.Text == ")") return names.ToArray();
                first = i + 1;
            }
            else if (token.Text is "(" or "[" or "{" or "<<") level++;
            else if (token.Text is ")" or "]" or "}" or ">>") level--;
        }

        return null;
    }

    // Run at build time. Do not execute workspace code or start an OTP node.
    public static void Generate(string root)
    {
        using var inventory = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "docs", "otp-inventory.json")));
        var tag = inventory.RootElement.GetProperty("Tag").GetString();
        var entries = new Dictionary<Function, Entry>();

        void Add(
            string module,
            string name,
            int arity,
            bool bif
        )
        {
            var key = new Function(module, name, arity);
            var args = Enumerable.Range(1, arity).Select(i => $"Arg{i}").ToArray();
            entries[key] = new Entry(
                module,
                name,
                args,
                $"{tag} · {module}:{key.Label}",
                bif
            );
        }
        foreach (var mod in inventory.RootElement.GetProperty("Modules").EnumerateArray())
        {
            string name = mod.GetProperty("Name").GetString()!;
            foreach (var export in mod.GetProperty("Exports").EnumerateArray())
                Add(
                    name,
                    export.GetProperty("Name").GetString()!,
                    export.GetProperty("Arity").GetInt32(),
                    false
                );
        }
        foreach (var bif in inventory.RootElement.GetProperty("Bifs").EnumerateArray())
        {
            var pair = bif.GetProperty("Name").GetString()!.Split(':');
            if (pair.Length == 2) Add(
                pair[0],
                pair[1],
                bif.GetProperty("Arity").GetInt32(),
                pair[0] == "erlang"
            );
        }

        var contracts = new SortedDictionary<string, Function[]>();
        var callbacks = new Regex(@"(?m)^-callback\s+([a-z]\w*|'[^']+')\s*\(");
        var optional = new Regex(@"(?ms)^-optional_callbacks\s*\((.*?)\)\s*\.");
        var specs = new Regex(@"(?m)^-spec\s+([a-z]\w*)\s*\(");
        var sources = Directory.EnumerateFiles(Path.Combine(
            root,
            "src",
            "Otp",
            "Original"
        ), "*.erl", SearchOption.AllDirectories)
            .Where(x => x.Replace('\\', '/').Contains(".Beam/Otp/")).Order(StringComparer.Ordinal);
        foreach (string path in sources)
        {
            string module = Path.GetFileNameWithoutExtension(path);
            var source = File.ReadAllText(path).ReplaceLineEndings("\n");
            var declared = callbacks.Matches(source).Select(m =>
                (Name: m.Groups[1].Value, Args: Parameters(source, m.Index + m.Length)))
                .Where(x => x.Args != null).Select(x => new Function(module, x.Name, x.Args!.Length)).Distinct().ToArray();
            if (declared.Length != 0)
            {
                var omitted = optional.Matches(source).SelectMany(m => Regex.Matches(m.Groups[1].Value, @"([a-z]\w*|'[^']+')\s*[/,]\s*(\d+)"))
                    .Select(m => new Function(module, m.Groups[1].Value, int.Parse(m.Groups[2].Value))).ToHashSet();
                contracts[module] = declared.Where(x => !omitted.Contains(x)).ToArray();
            }
            foreach (Match spec in specs.Matches(source))
            {
                var args = Parameters(source, spec.Index + spec.Length);
                if (args == null) continue;
                var key = new Function(module, spec.Groups[1].Value, args.Length);
                if (!entries.TryGetValue(key, out var entry)) continue;
                var prefix = source.AsSpan(0, spec.Index).TrimEnd();
                var summary = "";
                if (prefix.EndsWith("\"\"\"."))
                {
                    int index = prefix.LastIndexOf("-doc \"\"\"");
                    if (index >= 0 && index + 8 < prefix.Length - 4)
                    {
                        var paragraph = prefix[(index + 8)..^4].Trim().ToString().Split("\n\n")[0];
                        if (paragraph.Length <= 480) summary = "\n" + paragraph.Replace('\n', ' ');
                    }
                }
                entries[key] = entry with { Parameters = args, Documentation = entry.Documentation + summary };
            }
        }
        File.WriteAllBytes(BehaviourFile, JsonSerializer.SerializeToUtf8Bytes(contracts));
        File.WriteAllBytes(FileName, JsonSerializer.SerializeToUtf8Bytes(entries.Values,
            new JsonSerializerOptions { IgnoreReadOnlyProperties = true }));
        Console.WriteLine($"OTP exports and BIFs: {entries.Count}, documented: {entries.Values.Count(x => x.Documentation.Contains('\n'))}");
    }
}
