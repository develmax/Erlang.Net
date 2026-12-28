using System.Security.Cryptography;
using Erlang;
using static Erlang.Term;

if (args is not [var image, var profile, var destination])
    throw new ArgumentException("Expected an image, a case and an ETF output path.");

string name = Path.GetFileNameWithoutExtension(image);
bool usesLists = name is "ets_matchspec" or "ets_reverse_slice";
var code = File.ReadAllBytes(image);
string[] imports = usesLists ? ["erlang", "ets", "lists"] : ["erlang", "ets"];
var modules = new List<RuntimeModuleSelection>
{
    RuntimeModuleSelection.Managed("erlang"),
    usesLists ? RuntimeModuleSelection.Managed("ets", ["erlang", "lists"]) : RuntimeModuleSelection.Managed("ets")
};
if (usesLists)
    modules.Add(RuntimeModuleSelection.Managed("lists"));
modules.Add(RuntimeModuleSelection.BeamWithRegistryImports(name, code, imports));

var selection = new RuntimeLibrarySelection(modules);
var options = new RuntimeLibraryStartupOptions { DirtyCpuSchedulerCount = 1, DirtyIoSchedulerCount = 1 };
await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection, options, CancellationToken.None);
var providers = runtime.LibrarySelection.Modules;
if (providers.Count != imports.Length + 1)
    throw new InvalidDataException("Unexpected dependency count.");
foreach (var expected in imports)
{
    var source = providers.Single(row => row.Module == expected);
    if (source.Backend != RuntimeModuleBackend.Managed || source.InputSha256 != null)
        throw new InvalidDataException(expected);
}
var worker = providers.Single(row => row.Module == name);
var digest = Convert.ToHexString(SHA256.HashData(code));
if (worker.Backend != RuntimeModuleBackend.Beam || !StringComparer.OrdinalIgnoreCase.Equals(worker.InputSha256, digest))
    throw new InvalidDataException("Unexpected BEAM caller.");
Console.Error.WriteLine($"caller {name} {digest} managed {string.Join(",", imports)}");

var process = runtime.Spawn(async context =>
{
    try
    {
        var value = await runtime.Modules.Call(context, name, "run", A(profile));
        var data = ExternalTermFormat.Encode(value);
        File.WriteAllBytes(destination, data);
        Console.WriteLine($"{profile} {data.Length}");

        return A("ok");
    }
    catch (Exception error)
    {
        if (error is ErlangException guest)
            Console.Error.WriteLine($"{guest.Reason} {guest.StackTraceTerm}");
        Console.Error.WriteLine(error);
        throw;
    }
});

int seconds = name == "ets_reverse_slice" ? (profile == "single" ? 8 : 30) : 90;
var exit = await process.Completion.WaitAsync(TimeSpan.FromSeconds(seconds));
if (!exit.Equals(A("normal")) || !File.Exists(destination))
    throw new InvalidOperationException($"Missing result {exit}");
