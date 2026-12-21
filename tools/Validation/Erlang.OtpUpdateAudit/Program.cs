using System.Reflection;
using System.Text.Json;
using Erlang;

if (args is not [var admission, var output])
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
    ["code"] = Required("CodeLibraryDependencies"),
    ["dets"] = Required("DetsLibraryModuleNames"),
    ["io"] = Required("IoLibraryDependencies"),
    ["unicode"] = ["lists", "unicode_util"],
    ["string"] = ["erlang", "lists", "unicode", "unicode_util"],
    ["erl_comment_scan"] = ["string"]
};
async Task<ProcessRuntime> Start(IEnumerable<string> requested)
{
    var names = requested.ToHashSet(StringComparer.Ordinal);
    int before;
    do
    {
        before = names.Count;
        names.UnionWith(names.ToArray().SelectMany(name => dependencies.GetValueOrDefault(name) ?? []));
    }
    while (names.Count != before);

    var choices = names.Intersect(selectable).Select(name => RuntimeModuleSelection.Managed(name, dependencies.GetValueOrDefault(name))).ToList();
    string library = Path.Combine(Path.GetDirectoryName(admission)!, "installed", "lib");
    foreach (string name in names.Except(selectable))
    {
        string image = Directory.GetFiles(library, name + ".beam", SearchOption.AllDirectories)
            .Single(path => Path.GetFileName(Path.GetDirectoryName(path)) == "ebin");
        choices.Add(RuntimeModuleSelection.Beam(name, File.ReadAllBytes(image)));
    }

    return await ProcessRuntime.CreateAsync(new RuntimeLibrarySelection(choices), RuntimeNativePrimitives.InternalScalars413, CancellationToken.None);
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
        failures.Add(name, error.Message + " " + error.InnerException?.Message);
    }
}

await using var runtime = await Start(["string", "queue", "ordsets"]);
var registry = runtime.Modules;
await using var regex = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, registry, admission);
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

return samples.Count == 6 ? 0 : 1;
