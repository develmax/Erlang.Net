using System.Text.Json;
using Erlang.Compiler;

internal sealed class TestCatalog
{
    private readonly List<object> cases = [];
    private readonly string[] settings;
    private readonly Dictionary<string, string> overrides;

    private TestCatalog(string[] settings, string[][] rows)
    {
        this.settings = settings;
        overrides = rows.Where(row => row[0] == "Override").ToDictionary(row => row[1], row => row[2]);
        Compare = bool.Parse(settings[1]);
    }

    public bool Compare { get; }

    internal static TestCatalog? Create(string[][] rows) =>
        rows.SingleOrDefault(row => row[0] == "Test") is { } row ? new(row, rows) : null;

    internal string IncludePath(string? libraries) =>
        string.Join(Path.PathSeparator, new[] { libraries, Path.GetFullPath(settings[4]) }.Where(p => !string.IsNullOrEmpty(p)));

    internal void Add(string path, string backend, IEnumerable<(string Name, int Arity)> exports)
    {
        if (overrides.TryGetValue(Path.GetFileNameWithoutExtension(path), out var selected) && selected != backend)
            return;
        var tests = exports.Where(e => e.Arity == 0 && (e.Name.EndsWith("_test", StringComparison.Ordinal)
            || e.Name.EndsWith("_test_", StringComparison.Ordinal))).OrderBy(e => e.Name, StringComparer.Ordinal).ToArray();
        if (tests.Length == 0)
            return;
        var text = File.ReadAllText(path);
        var tokens = Lexer.Scan(text).ToArray();
        foreach (var test in tests)
        {
            int index = -1;
            for (int i = 0; i + 3 < tokens.Length; i++)
            {
                if (tokens[i].Text == test.Name && tokens[i + 1].Text == "(" && tokens[i + 2].Text == ")"
                    && tokens[i + 3].Text is "->" or "when")
                {
                    index = i;
                    break;
                }
            }
            int line = index < 0 ? 1 : 1 + text.AsSpan(0, tokens[index].Start).Count('\n');
            cases.Add(new { Module = Path.GetFileNameWithoutExtension(path), Function = test.Name, Backend = backend, File = path, Line = line });
        }
    }

    internal void Save(string output, string[][] rows, OtpExport? otp)
    {
        if (!int.TryParse(settings[3], out int timeout) || timeout is < 1 or > 86400)
            throw new InvalidDataException("ErlangTestTimeoutSeconds must be between 1 and 86400.");
        var sources = rows.Where(r => r[0] == "Source").Select(r => r[1]).ToArray();
        var names = sources.Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal);
        string[] references = Compare ? otp!.Images().Where(p => !names.Contains(p.Key)).Select(p => p.Value).ToArray() : [];
        var catalog = new
        {
            Cases = cases,
            Compare,
            Timeout = timeout,
            Root = settings[2] == "" ? "" : Path.GetFullPath(settings[2]),
            Include = Path.GetFullPath("include"),
            Sources = sources,
            References = references
        };
        File.WriteAllText(Path.Combine(output, "tests.json"), JsonSerializer.Serialize(catalog));
    }
}
