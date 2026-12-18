using System.Text.Json;
using Erlang;
using Erlang.Compiler;

using var request = JsonDocument.Parse(File.ReadAllBytes(args.Single()));
var input = request.RootElement;
string Read(string key) => input.GetProperty(key).GetString()!;
string source = Read("source");
string cwd = Read("cwd");
var includes = new List<string>();
var debug = new List<Term>();
var definitions = new Dictionary<string, Term>(StringComparer.Ordinal);
foreach (var option in input.GetProperty("options").EnumerateArray())
{
    string name = option[0].GetString()!;
    switch (name)
    {
        case "outdir":
        case "return":
        case "report":
        case "report_errors":
        case "report_warnings":
        case "return_errors":
        case "return_warnings":
        case "verbose":
            break;
        case "i":
            string directory = option[1].GetString()!;
            includes.Add(directory);
            debug.Add(Term.Tuple(Term.A(name), Term.String(directory)));
            break;
        case "d":
            string key = option[1].GetString()!;
            definitions[key] = option.GetArrayLength() == 2
                ? Term.A("true")
                : ExternalTermFormat.Decode(option[2].GetBytesFromBase64());
            debug.Add(option.GetArrayLength() == 2
                ? Term.Tuple(Term.A(name), Term.A(key))
                : Term.Tuple(Term.A(name), Term.A(key), definitions[key]));
            break;
        case "no_spawn_compiler_process":
        case "debug_info":
        case "no_docs":
        case string warning when warning.StartsWith("warn_", StringComparison.Ordinal)
            || warning.StartsWith("nowarn_", StringComparison.Ordinal):
            debug.Add(Term.A(name));
            break;
        default:
            throw new NotSupportedException(name);
    }
}

var libraries = new Dictionary<string, BeamIncludeSearchDirectory>(StringComparer.Ordinal);
foreach (var item in input.GetProperty("paths").EnumerateArray())
{
    string path = item.GetString()!;
    if (Path.GetFileName(path) == "ebin" && Directory.Exists(path))
    {
        string root = path[..^"/ebin".Length];
        string app = Path.GetFileName(root).Split('-')[0];
        libraries.TryAdd(app, new BeamIncludeSearchDirectory(root, root));
    }
}

var debugInfo = Term.A("debug_info");
if (!debug.Contains(debugInfo))
{
    throw new NotSupportedException(nameof(debugInfo));
}

var options = debug.Where(value => !value.Equals(debugInfo)).Prepend<Term>(debugInfo).ToArray();
var profile = new BeamReleaseBuildProfile(
    Read("version"),
    source,
    cwd,
    includes,
    [],
    RecordedCompileOptions: options,
    RecordedDebugOptions: debug.Where(term => term is not TupleTerm { Items.Count: 3 }).ToArray(),
    RecordSourceFileInLineTable: true,
    PreprocessorDefinitions: definitions,
    EmitDocumentation: !debug.Contains(Term.A("no_docs"))
)
{
    IncludePathMap = new BeamIncludePathMap(
        source,
        new BeamIncludeSearchDirectory(cwd, "."),
        includes.Select(path => new BeamIncludeSearchDirectory(Path.GetFullPath(path, cwd), path)).ToArray(),
        libraries
    )
};
var beam = CodeGeneration.CompileBeamFile(source, buildProfile: profile);
File.WriteAllBytes(Read("target"), beam);
