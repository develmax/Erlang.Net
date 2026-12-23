namespace Erlang.Analysis;

/// <summary>A single snapshot of Erlang abstract forms. Tuples use object arrays,
/// lists use List&lt;object&gt; and atoms use strings. Locations can be line numbers.</summary>
public partial class AnalysisModule
{
    public sealed record Finding(int Location, string Code, string Message);
    private readonly List<Finding> findings = [];
    internal readonly HashSet<Function> definitions = [];
    internal readonly Dictionary<Function, object> contracts = [];
    internal readonly HashSet<Function> optional = [];
    internal readonly Dictionary<Function, object> specs = [];
    internal readonly List<object[]> functions = [];
    internal readonly List<(Function Function, int Offset)> expandedCalls = [];
    internal bool parsed;
    internal bool incomplete;
    public string Module { get; internal set; } = "";
    internal HashSet<Function> Exports { get; } = [];
    internal Dictionary<(string Name, int Arity), string> Imports { get; } = [];
    internal HashSet<string> Dependencies { get; } = [];
    public IReadOnlyList<Finding> Findings => findings;

    internal AnalysisModule() { }

    public AnalysisModule(string name, IEnumerable<object[]> forms)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Module = name;
        foreach (var form in forms)
        {
            switch (form)
            {
                case ["attribute", _, "record", object[] layout]:
                    DefineRecord(layout);
                    break;
                case ["attribute", _, "export", var exports]:
                    foreach (var fn in Items(exports).OfType<object[]>())
                        Exports.Add(new(Module, (string)fn[0], Number(fn[1])));
                    break;
                case ["attribute", _, "import", object[] import] when import is [string owner, var names]:
                    foreach (var fn in Items(names).OfType<object[]>())
                        Imports[((string)fn[0], Number(fn[1]))] = owner;
                    break;
                case ["attribute", _, "callback", object[] callback] when callback is [object[] nameAndArity, var patterns]:
                    contracts[new(Module, (string)nameAndArity[0], Number(nameAndArity[1]))] = patterns;
                    break;
                case ["attribute", _, "optional_callbacks", var omitted]:
                    foreach (var item in Items(omitted).OfType<object[]>())
                        optional.Add(new(Module, (string)item[0], Number(item[1])));
                    break;
                case ["attribute", _, "spec", object[] signature] when signature is [object[] id, var clauses]:
                    specs[new(Module, (string)id[0], Number(id[1]))] = clauses;
                    break;
                case ["attribute", _, "type" or "opaque", object[] alias]:
                    RegisterType(alias, form[2] is "opaque");
                    break;
                case ["attribute", _, "export_type", var types]:
                    foreach (var item in Items(types).OfType<object[]>()) exportedTypes.Add(((string)item[0], Number(item[1])));
                    break;
                case ["function", _, string function, var arity, _]:
                    functions.Add(form);
                    definitions.Add(new(Module, function, Number(arity)));
                    Visit(form);
                    break;
            }
        }
        parsed = true;
    }

    private void Visit(object node)
    {
        if (node is object[] tuple && tuple is ["remote", _, object[] owner, _] && owner is ["atom", _, string name])
            Dependencies.Add(name);
        if (node is object[] form && form is ["function", object[] moduleNode, _, _] &&
            moduleNode is ["atom", _, string moduleName]) Dependencies.Add(moduleName);
        if (node is object[] call && call is ["call", _, _, var args] &&
            Items(args).ToArray() is [object[] mod, _, _] && mod is ["atom", _, string atom]) Dependencies.Add(atom);
        if (node is IEnumerable<object> terms)
            foreach (var child in terms) Visit(child);
    }

    internal static int Number(object n) => Convert.ToInt32(n);

    internal virtual IEnumerable<object> Items(object input) => (IEnumerable<object>)input;

    internal virtual int SourceOffset(object location) => Number(location is object[] pair ? pair[0] : location);

    internal virtual int? Definition(Function key) => null;

    internal virtual void Prepare(IAnalysisWorkspace workspace) { }

    internal virtual void Report(
        int start,
        string code,
        string message,
        int severity = 1
    )
        => findings.Add(new(start, code, message));

    private sealed class Project(AnalysisModule[] sources, PersistentLookupTable references) : IAnalysisWorkspace
    {
        public bool Batch => true;

        public IEnumerable<AnalysisModule> Sources() => sources;

        public IEnumerable<AnalysisModule> Modules(string name) => sources.Where(x => x.Module == name);

        public PersistentLookupTable ReferencesFor(AnalysisModule source) => references;
    }

    public sealed record UpdateResult(PersistentLookupTable Cache, PersistentLookupTable Exports, string[] Reused);

    /// <summary>Analyze the supplied snapshots together and return their public interfaces.</summary>
    public static PersistentLookupTable Analyze(IEnumerable<AnalysisModule> sources, PersistentLookupTable? references = null)
    {
        var modules = sources.ToArray();

        return Update(
            modules,
            modules.ToDictionary(m => m.Module, _ => ""),
            new(),
            references
        ).Exports;
    }

    /// <summary>Each input key must cover all source text, included files and build options for the module.</summary>
    public static UpdateResult Update(
        IEnumerable<AnalysisModule> sources,
        IReadOnlyDictionary<string, string> inputs,
        PersistentLookupTable previous,
        PersistentLookupTable? references = null
    )
    {
        var modules = sources.ToArray();
        if (modules.Length != inputs.Count || modules.Select(m => m.Module).Distinct().Count() != modules.Length ||
            modules.Any(m => !inputs.ContainsKey(m.Module)))
            throw new ArgumentException("Expected exactly one input identity per module.", nameof(inputs));
        references ??= new();
        var project = new Project(modules, references);
        var reusable = previous.Reusable(inputs, references);
        var saved = previous.Modules.ToDictionary(m => m.Name);
        List<string> reused = [];
        foreach (var doc in modules)
        {
            doc.batch = null;
            doc.summaries = null;
            doc.findings.Clear();
            doc.signatures.Clear();
            doc.inferredTypes.Clear();
            doc.variableTypes.Clear();
            if (reusable.Contains(doc.Module) && doc.Restore(saved[doc.Module])) reused.Add(doc.Module);
        }
        foreach (var doc in modules) doc.CheckTypes(project);
        var exports = new PersistentLookupTable { Modules = modules.Select(m => m.Snapshot(true)).ToArray() };
        var cache = new PersistentLookupTable
        {
            Modules = modules.Select(m => m.Snapshot(false, inputs[m.Module])).ToArray(),
            External = references.Digests()
        };

        return new(cache, exports, reused.ToArray());
    }
}
