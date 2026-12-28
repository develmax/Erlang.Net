using System.Reflection;
using System.Text.Json;
using Erlang;

if (args is ["--check-startup", var fixture])
{
    return await StartupBoundaryAudit.Run(fixture);
}

if (args is ["--check-pin", var imagePath, "2" or "4"])
{
    return await ComparisonPinAudit.Run(imagePath, args[2] == "4");
}

if (args is not [var admission, var output, ..] || args.Length > 4 || admission == "--contracts" && args.Length != 4)
{
    return 2;
}

var selectable = (string[])typeof(ModuleRegistry).Assembly.GetType("Erlang.LibrarySelectionNames", true)!
    .GetField("ManagedModules", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
static string[] Required(string type)
    => (string[])typeof(ModuleRegistry).Assembly.GetType("Erlang." + type, true)!
        .GetField("Required", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

var dependencies = new Dictionary<string, string[]>
{
    ["erl_parse"] = ["epp", "erl_anno", "erl_internal", "eval_bits", "maps", "proplists"],
    ["erl_scan"] = ["erl_anno", "math", "proplists"],
    ["io_lib"] = ["io_lib_format", "io_lib_fread", "io_lib_pretty", "maps"],
    ["io_lib_format"] = ["string", "unicode", "maps", "lists"],
    ["dets_server"] = ["gen_server", "supervisor", "ets"],
    ["dets_sup"] = ["supervisor"],
    ["code_server"] = ["maps"],
    ["calendar"] = Required("CalendarLibraryNames"),
    ["code"] = Required("CodeLibraryDependencies"),
    ["dets"] = Required("DetsLibraryModuleNames"),
    ["io"] = Required("IoLibraryDependencies"),
    ["unicode"] = ["lists", "unicode_util"],
    ["string"] = ["erlang", "lists", "unicode", "unicode_util"],
    ["erl_comment_scan"] = ["string"]
};
async Task<ProcessRuntime> Start(IEnumerable<string> requested, string? original = null)
{
    var names = requested.ToHashSet(StringComparer.Ordinal);
    int before;
    do
    {
        before = names.Count;
        names.UnionWith(names.ToArray().SelectMany(name => dependencies.GetValueOrDefault(name) ?? []));
    }
    while (names.Count != before);

    // The original spawn_request wrapper enters the erts_internal native stub.
    var managed = names.Intersect(selectable)
        .Where(name => name != original && !(original == "erlang" && name == "erts_internal"))
        .ToArray();
    var choices = managed.Select(name => RuntimeModuleSelection.Managed(name, dependencies.GetValueOrDefault(name))).ToList();
    foreach (string name in names.Except(managed))
    {
        choices.Add(RuntimeModuleSelection.BeamWithRegistryImports(name, Image(name), names));
    }

    if (names.Contains("prim_file") && names.Contains("code"))
        return await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(choices),
            new RuntimeLibraryStartupOptions(
                RuntimeNativePrimitives.PersistentTermCore,
                bootstrapFileSystem: true),
            CancellationToken.None
        );

    return await ProcessRuntime.CreateAsync(
        new RuntimeLibrarySelection(choices),
        names.Contains("persistent_term") && original is null
            ? RuntimeNativePrimitives.InternalScalars413
            : RuntimeNativePrimitives.InternalScalars413 | RuntimeNativePrimitives.PersistentTermCore,
        CancellationToken.None
    );
}

var libraryRoot = Path.Combine(Path.GetDirectoryName(admission)!, "installed", "lib");
Dictionary<string, string>? pinnedImages = null;
if (args is ["--contracts", var repository, var inputs, var report])
{
    libraryRoot = Path.Combine(
        repository,
        "src",
        "Otp",
        "Original"
    );
    pinnedImages = Directory.EnumerateFiles(libraryRoot, "*.beam", SearchOption.AllDirectories)
        .Where(path => Path.GetFileName(Path.GetDirectoryName(path)) is "Otp" or "ebin")
        .ToDictionary(path => Path.GetFileNameWithoutExtension(path), StringComparer.Ordinal);

    return await ManagedContractAudit.Run(
        repository,
        inputs,
        report,
        selectable,
        pinnedImages,
        Start
    );
}

byte[] Image(string name)
{
    string path = pinnedImages is not null
        ? pinnedImages[name]
        : Directory.GetFiles(libraryRoot, name + ".beam", SearchOption.AllDirectories)
            .Single(candidate => Path.GetFileName(Path.GetDirectoryName(candidate)) == "ebin");

    return File.ReadAllBytes(path);
}

bool strictRejected = false;
try
{
    var parser = RuntimeModuleSelection.Beam("erl_parse", Image("erl_parse"));
    await using var restricted = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection([parser]), RuntimeNativePrimitives.InternalScalars413, CancellationToken.None);
}
catch (InvalidOperationException error) when (error.InnerException is NotSupportedException)
{
    strictRejected = true;
}

var comparisons = new Dictionary<string, int>();
if (args.Length >= 3)
{
    var cases = Cons.Items(ExternalTermFormat.Decode(File.ReadAllBytes(args[2]))).Select(row => Cons.Items(row).ToArray()).ToArray();
    foreach (bool original in new[] { false, true })
    {
        var choice = original
            ? RuntimeModuleSelection.BeamWithRegistryImports("erts_internal", Image("erts_internal"), [])
            : RuntimeModuleSelection.Managed("erts_internal");
        await using var engine = await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection([choice]), RuntimeNativePrimitives.InternalScalars413, CancellationToken.None);
        int matched = 0;
        var check = engine.Spawn(async context =>
        {
            foreach (var row in cases)
            {
                var result = await engine.Modules.Call(
                    context,
                    "erts_internal",
                    "cmp_term",
                    row[0],
                    row[1],
                    row[2],
                    row[3]
                );
                if (result is Integer actual && row[4] is Integer expected && actual.Value == expected.Value)
                    matched++;
                else
                    Console.Error.WriteLine(string.Join(" ", row.Select(x => x.ToString())) + " => " + result);
            }

            return Term.A("ok");
        });
        var exit = await check.Completion.WaitAsync(TimeSpan.FromSeconds(90));
        if (exit is not Atom { Name: "normal" } || matched != cases.Length)
        {
            Console.Error.WriteLine(exit);

            return 1;
        }

        comparisons.Add(choice.Backend.ToString(), matched);
    }
}

var exports = new Dictionary<string, string[]>();
var failures = new Dictionary<string, string>();
foreach (string name in selectable)
{
    try
    {
        await using var instance = await Start([name]);
        exports.Add(
            name,
            instance.Modules.Exports.Where(e => e.Module == name)
            .Select(e => e.Function + "/" + e.Arity).Order(StringComparer.Ordinal).ToArray()
        );
    }
    catch (Exception error)
    {
        Console.Error.WriteLine(error);
        failures.Add(name, error.Message + " " + error.InnerException?.Message);
    }
}

await using var runtime = await Start(["string", "queue", "ordsets", "code", "io", "dets", "erts_internal"]);
var registry = runtime.Modules;
bool behavior = args.Length != 4 || await BehaviorAudit.Run(runtime, args[3], output + ".behavior.json");
await using var regex = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, registry, admission);
var comparisonFlags = registry.HasExport("erts_internal", "cmp_term", 4);
var samples = new Dictionary<string, string>();
var process = runtime.Spawn(async caller =>
{
    async Task Probe(string module, string function, params Term[] arguments)
    {
        var value = await registry.Call(
            caller,
            module,
            function,
            arguments
        );
        samples.Add(module + ":" + function, Convert.ToBase64String(ExternalTermFormat.Encode(value)));
    }

    var list = Cons.From([Term.A("a"), Term.A("b")]);
    await Probe(
        "lists",
        "reverse",
        list,
        Cons.From([Term.A("c")])
    );
    await Probe("queue", "reverse", Term.Tuple(Cons.From([Term.A("c")]), list));
    await Probe(
        "ordsets",
        "union",
        list,
        Cons.From([Term.A("b"), Term.A("c")])
    );
    await Probe("string", "uppercase", Term.String("Hello"));
    await Probe("code", "objfile_extension");
    await Probe("io", "printable_range");
    await Probe("dets", "info", Term.A("otp_update_missing_table"));
    await Probe(
        "erts_internal",
        "cmp_term",
        Term.I(1),
        new FloatTerm(1.0)
    );
    await Probe("erl_parse", "abstract", Term.Tuple(Term.A("ok"), Term.I(17)));
    await Probe(
        "io_lib",
        "format",
        Term.String("~B"),
        Term.List(Term.I(17))
    );
    await Probe(
        "erlang",
        "is_builtin",
        Term.A("erts_internal"),
        Term.A("cmp_term"),
        Term.I(4)
    );
    if (comparisonFlags)
    {
        var pairs = new (Term First, Term Second)[]
        {
            (Term.I(1), new FloatTerm(1.0)),
            (new FloatTerm(-0.0), new FloatTerm(0.0)),
            (new BitString(new byte[] { 255 }), new BitString(new byte[] { 0, 0 })),
            (Term.Tuple(Term.I(2), Term.A("a")), Term.Tuple(Term.I(2), Term.A("b"))),
            (list, list),
            (Term.I(7), Term.I(-3))
        };
        var values = new List<Term>();
        foreach (var (first, second) in pairs)
        {
            foreach (string exact in new[] { "false", "true" })
            {
                foreach (string only in new[] { "false", "true" })
                {
                    values.Add(await registry.Call(
                        caller,
                        "erts_internal",
                        "cmp_term",
                        first,
                        second,
                        Term.A(exact),
                        Term.A(only)
                    ));
                }
            }
        }

        foreach (var flags in new (Term, Term)[] { (Term.I(0), Term.A("true")), (Term.A("false"), Term.I(1)) })
        {
            try
            {
                values.Add(await registry.Call(
                    caller,
                    "erts_internal",
                    "cmp_term",
                    list,
                    list,
                    flags.Item1,
                    flags.Item2
                ));
            }
            catch (ErlangException error)
            {
                values.Add(error.Reason);
            }
        }

        samples.Add("erts_internal:cmp_term/4", Convert.ToBase64String(ExternalTermFormat.Encode(Cons.From(values))));
    }
    await Probe("re", "version");
    await Probe(
        "re",
        "run",
        Term.String("abc123"),
        Term.String("^[a-z]+")
    );

    return Term.A("ok");
});
var reason = await process.Completion.WaitAsync(TimeSpan.FromSeconds(45));
await File.WriteAllTextAsync(
    output,
    JsonSerializer.Serialize(
        new
        {
            strictRejected,
            comparisons,
            imports = runtime.LibrarySelection.Modules.ToDictionary(m => m.Module, m => m.RegistryImports),
            selectable,
            selected = runtime.LibrarySelection.Modules.Select(m => m.Module),
            failures,
            exports,
            samples,
            exit = reason.ToString()
        },
        new JsonSerializerOptions { WriteIndented = true }
    )
);

return behavior && samples.Count == (comparisonFlags ? 14 : 13) && strictRejected && failures.Count == 0 && reason is Atom { Name: "normal" } ? 0 : 1;
