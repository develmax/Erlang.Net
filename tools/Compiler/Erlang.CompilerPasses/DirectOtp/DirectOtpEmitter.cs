using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;

// The compiler's in-process EPP, lint and predefined-function pass run
// here at development time. Only emitted Term operations ship in the OTP
// library. Unsupported source forms stop generation before any file is written.
internal sealed class DirectOtpEmitter
{
    internal sealed record Function(
        string Mfa,
        string Method,
        int Line,
        int Clauses,
        string[] SourceCalls,
        string[] RegistryCalls,
        bool ImplicitFunctionClause,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string[]? DynamicCalls = null
    );

    internal sealed record Module(
        DirectOtpPlan.Input Input,
        string Generated,
        string GeneratedSha256,
        Function[] Functions,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        DirectOtpGraph.Closure? Closure
    );

    private readonly SortedDictionary<string, string> atoms = new(StringComparer.Ordinal);
    internal SortedDictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
    internal List<Module> Modules { get; } = [];
    internal List<Module> LinkedModules { get; } = [];
    internal List<Module> TraversalModules { get; } = [];
    internal List<Module> ControlModules { get; } = [];
    internal List<Module> ServiceModules { get; } = [];
    internal List<Module> ServerModules { get; } = [];
    internal List<Module> ManagerModules { get; } = [];
    internal List<Module> LibraryModules { get; } = [];
    internal List<Module> CompilerModules { get; } = [];
    internal List<Module> DataModules { get; } = [];

    private List<Module> Group(DirectOtpProfile profile) => profile switch
    {
        DirectOtpProfile.Standalone => Modules,
        DirectOtpProfile.Linked => LinkedModules,
        DirectOtpProfile.Traversal => TraversalModules,
        DirectOtpProfile.Control => ControlModules,
        DirectOtpProfile.Service => ServiceModules,
        DirectOtpProfile.Server => ServerModules,
        DirectOtpProfile.Manager => ManagerModules,
        DirectOtpProfile.Library => LibraryModules,
        DirectOtpProfile.Compiler => CompilerModules,
        DirectOtpProfile.Data => DataModules,
        _ => throw new InvalidDataException(DirectOtpDiagnostics.Pin)
    };

    internal static string Mfa(string function, long arity) => function + "/" + Number(arity);

    private static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Identifier(string value)
    {
        var result = new StringBuilder();
        foreach (char c in value)
        {
            if (char.IsAsciiLetterOrDigit(c) || c == '_')
                result.Append(c);
            else
                result.Append(N.CodepointPrefix).Append(((int)c).ToString(N.IdentifierFormat, CultureInfo.InvariantCulture));
        }

        return result.ToString();
    }

    internal string Atom(string name)
    {
        string id = N.AtomPrefix + Identifier(name);
        if (!atoms.TryAdd(id, name) && atoms[id] != name)
            throw new InvalidDataException(DirectOtpDiagnostics.Source + name);

        return "A." + id;
    }

    internal static string Method(string function, long arity)
        => N.FunctionPrefix + Identifier(function) + "_" + Number(arity);

    internal static string Body(string function, long arity)
        => N.BodyPrefix + Identifier(function) + "_" + Number(arity);

    private static DirectOtpCode Start(string name, DirectOtpSource? source = null)
    {
        var code = new DirectOtpCode();
        code.Line(N.Generated.TrimEnd());
        if (source is not null)
        {
            foreach (string notice in source.Notices)
                code.Line("// " + notice);
            code.Line("// " + source.Input.Origin);
        }
        code.Line(N.Description.TrimEnd());
        if (source is not null)
            code.Line("using A = Erlang." + N.Atoms + ";");
        code.Line("namespace Erlang;");
        code.Line();
        code.Line("internal static class " + name);
        code.Begin();

        return code;
    }

    private string Finish(string path, DirectOtpCode code)
    {
        code.End();
        byte[] bytes = Encoding.UTF8.GetBytes(code.ToString());
        Files.Add(path, bytes);

        return DirectOtpPlan.Hash(bytes);
    }

    private Function WriteFunction(DirectOtpCode code, object[] function, DirectOtpGraph? graph)
    {
        string name = (string)function[2];
        string term = Atom(name);
        int arity = checked((int)(long)function[3]);
        int line = DirectOtpClause.SourceLine(function[1]);
        if (line == 0 && (name != N.Behaviour || arity != 1))
            throw DirectOtpClause.Unsupported(function);
        string method = Method(name, arity);
        string key = Mfa(name, arity);
        bool local = graph?.Mode(key) == DirectOtpGraph.Kind.Local;
        bool branch = graph?.Mode(key) == DirectOtpGraph.Kind.Branch;
        var calls = new SortedSet<string>(StringComparer.Ordinal);
        var imports = new SortedSet<string>(StringComparer.Ordinal);
        const string parameters = "(ProcessContext context, IReadOnlyList<Term> args)";
        code.Line();
        if (local)
        {
            string body = Body(name, arity);
            if (graph!.Exported(key))
            {
                code.Line("private static ValueTask<Term> " + method + parameters);
                code.Line("    => ValueTask.FromResult(" + body + "(context, args));");
                code.Line();
            }
            method = body;
            code.Line("private static Term " + method + parameters);
        }
        else
        {
            string prefix = branch ? "private static async " : "private static ";
            code.Line(prefix + "ValueTask<Term> " + method + parameters);
        }
        code.Begin();
        int count = 0;
        bool exhaustive = false;
        foreach (object clause in P.Each(function[4]))
        {
            if (exhaustive)
                throw DirectOtpClause.Unsupported(clause);
            var writer = new DirectOtpClause(
                this,
                calls,
                term,
                count++,
                graph,
                imports,
                local
            );
            exhaustive = writer.Emit(code, clause, arity);
        }
        if (count == 0)
            throw DirectOtpClause.Unsupported(function);
        if (!exhaustive)
        {
            List<string> arguments = ["context", "Module", term, "args", Number(line)];
            if (graph is not null)
                arguments.Add("A.Source_" + graph.Module);
            code.Arguments("throw DirectOtpFailure.Clause(", arguments, ");");
        }
        code.End();

        return new Function(
            Mfa(name, arity),
            method,
            line,
            count,
            calls.ToArray(),
            imports.ToArray(),
            !exhaustive
        );
    }

    internal void Emit(DirectOtpSource source)
    {
        var policy = source.Linked ? new DirectOtpGraph(source) : null;
        var walk = source.Traversal ? new DirectOtpTraversalGraph(source) : null;
        string module = source.Input.Module;
        string name = N.ModulePrefix + module;
        string path = N.OutputDirectory + name + N.GeneratedExtension;
        var code = Start(name, source);
        code.Line("private const string Module = " + N.Selection + ".Name_" + module + ";");
        code.Line();
        code.Line("internal static void Register(ModuleRegistry registry)");
        code.Begin();
        code.Line("registry.InstallPreloaded(target =>");
        code.Begin();
        foreach (object[] function in source.Functions)
        {
            var operation = (string)function[2];
            var arity = (long)function[3];
            if (!source.Input.Exports.Contains(Mfa(operation, arity), StringComparer.Ordinal))
                continue;
            code.Arguments(
                "target.RegisterReviewedManagedLibrary789(",
                ["Module", Atom(operation), Number(arity), Method(operation, arity)],
                ");"
            );
        }
        code.End(");");
        code.End();
        var graph = source.Functions.Where(function => walk?.Omitted(function) != true).Select(function => walk is null
            ? WriteFunction(code, function, policy)
            : new DirectOtpTraversalFunction(
                this,
                walk,
                code,
                function
            ).Emit()).ToArray();
        if (walk?.Callback is { } callback)
        {
            var lifted = new DirectOtpTraversalFunction(
                this,
                walk,
                code,
                callback
            );
            graph = [.. graph, lifted.Emit()];
        }
        if (walk is { Library: true })
        {
            // A nested callback discovered while emitting a lifted function
            // appends another validated FunT entry to this work list.
            for (int index = 0; index < walk.Lifted.Count; index++)
            {
                object[] body = walk.Lifted[index];
                var lifted = new DirectOtpTraversalFunction(
                    this,
                    walk,
                    code,
                    body
                );
                graph = [.. graph, lifted.Emit()];
            }
        }
        if (graph.Select(row => row.Method).Distinct(StringComparer.Ordinal).Count() != graph.Length)
            throw new InvalidDataException(DirectOtpDiagnostics.Exports + module);
        var closure = policy?.Validate(graph) ?? walk?.Validate(graph);
        var entries = graph.Where(function => source.Input.Exports.Contains(function.Mfa, StringComparer.Ordinal)).ToArray();
        Group(source.Profile).Add(new Module(
            source.Input,
            path,
            Finish(path, code),
            entries,
            closure
        ));
    }

    internal void EmitShared()
    {
        var profiles = Enum.GetValues<DirectOtpProfile>();
        var all = profiles.SelectMany(Group).ToArray();
        var linked = all.Where(module => module.Closure is not null).ToArray();
        var terms = Start(N.Atoms);
        terms.Line("internal const string BehaviourError = " + JsonSerializer.Serialize(N.SyntheticBehaviour) + ";");
        foreach (var row in linked)
            terms.Line("internal const string Source_" + row.Input.Module + " = " + JsonSerializer.Serialize(row.Input.StackFile) + ";");
        foreach (var row in all.Where(entry => entry.Input.CallbackFingerprint is not null))
            terms.Line("internal const string Fingerprint_" + row.Input.Module + " = " + JsonSerializer.Serialize(row.Input.CallbackFingerprint) + ";");
        foreach (var pair in atoms)
            terms.Line("internal const string " + pair.Key + " = " + JsonSerializer.Serialize(pair.Value) + ";");
        Finish(N.OutputDirectory + N.Atoms + N.GeneratedExtension, terms);

        var names = Start(N.Selection);
        var catalog = Start(N.Catalog);
        catalog.Line("internal static void Register(ModuleRegistry registry, string name)");
        catalog.Begin();
        catalog.Line("switch (name)");
        catalog.Begin();
        var byModule = all.ToDictionary(row => row.Input.Module, StringComparer.Ordinal);
        foreach (var row in all)
        {
            string module = row.Input.Module;
            names.Line("internal const string Name_" + module + " = " + JsonSerializer.Serialize(module) + ";");
            catalog.Line("case " + N.Selection + ".Name_" + module + ":");
            catalog.Line("    " + N.ModulePrefix + module + ".Register(registry);");
            catalog.Line("    break;");
        }
        catalog.Line("default:");
        catalog.Line("    throw new ArgumentOutOfRangeException(nameof(name));");
        catalog.End();
        catalog.End();
        Finish(N.OutputDirectory + N.Catalog + N.GeneratedExtension, catalog);
        foreach (var profile in profiles)
        {
            names.Line("internal static readonly string[] " + profile + " =");
            names.Line("[");
            foreach (var row in Group(profile))
                names.Line("    Name_" + row.Input.Module + ",");
            names.Line("];");
        }
        var spreads = profiles.Select(profile => ".. " + profile);
        names.Line("internal static readonly string[] All = [" + string.Join(", ", spreads) + "];");
        names.Line();
        var api = new SortedDictionary<string, (string Owner, string Function, int Arity)[]>(StringComparer.Ordinal);
        foreach (var row in linked)
        {
            var closure = row.Closure!;
            var calls = row.Functions.Concat(closure.PrivateFunctions).SelectMany(function => function.RegistryCalls)
                .Concat(closure.CallbackEntries);
            var bindings = new List<(string Owner, string Function, int Arity)>();
            foreach (string call in calls.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                string[] pair = call.Split(':');
                int separator = pair[1].LastIndexOf('/');
                int arity = int.Parse(pair[1].AsSpan(separator + 1), CultureInfo.InvariantCulture);
                string owner = "SupervisorLibraryNames.Module";
                if (pair[0] == DirectOtpTraversalNames.Lists)
                    owner = "ListModuleNames.Module";
                else if (pair[0] == DirectOtpControlNames.Ets)
                    owner = "RuntimeEtsFacetNames.Module";
                else if (pair[0] == N.Erlang)
                    owner = "ErlangModuleNames.Module";
                else if (DirectOtpServiceNames.Library(pair[0]))
                    owner = "Library_" + Identifier(pair[0]);
                else if (pair[0] != N.Supervisor)
                {
                    if (!byModule.TryGetValue(pair[0], out var target) || !target.Input.Exports.Contains(pair[1], StringComparer.Ordinal))
                        throw new InvalidDataException(DirectOtpDiagnostics.Exports + call);
                    owner = "Name_" + pair[0];
                }
                bindings.Add((owner, pair[1][..separator], arity));
            }
            api.Add(row.Input.Module, bindings.ToArray());
        }
        var libraries = linked.SelectMany(module => module.Closure!.RequiredModules)
            .Where(DirectOtpServiceNames.Library).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        foreach (string library in libraries)
            names.Line("private const string Library_" + Identifier(library) + " = " + JsonSerializer.Serialize(library) + ";");
        foreach (var name in api.Values.SelectMany(values => values).Select(call => call.Function)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            names.Line("private const string Operation_" + Identifier(name) + " = " + JsonSerializer.Serialize(name) + ";");
        names.Line();
        names.Line("internal static (string Module, string Function, int Arity)[] Imports(string module) => module switch");
        names.Begin();
        foreach (var (module, bindings) in api)
        {
            names.Line("Name_" + module + " =>");
            names.Line("[");
            foreach (var (owner, function, arity) in bindings)
                names.Line("    (" + owner + ", Operation_" + Identifier(function) + ", " + Number(arity) + "),");
            names.Line("],");
        }
        names.Line("_ => []");
        names.End(";");
        names.Line();
        names.Line("internal static string[] Required(string module) => Imports(module)");
        names.Line("    .Select(call => call.Module)");
        names.Line("    .Where(name => name != module)");
        names.Line("    .Distinct(StringComparer.Ordinal)");
        names.Line("    .Order(StringComparer.Ordinal)");
        names.Line("    .ToArray();");
        Finish(N.ModulesFile, names);
    }
}
